#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// One-click Unity Editor installer for the AoTWA Titan FBX models placed under Assets/Models/Titan Models.
/// Configures Humanoid rigs, creates URP Lit materials mapped to the extracted textures,
/// and builds clean variant prefabs under Assets/Resources/TitanVariants/.
/// </summary>
public static class AOTAwakensTitanInstaller
{
    const string OutputPrefabDir = "Assets/Resources/TitanVariants";
    const string OutputMaterialDir = "Assets/Resources/TitanVariants/Materials";
    const string AttackTitanPrefabPath = "Assets/Resources/AttackTitan/ErenTitan.prefab";
    const string AttackTitanBackupPath = "Assets/Resources/AttackTitan/ErenTitan_Backup.prefab";
    const string AttackTitanControllerPath = "Assets/Models/AttackTitan/AttackTitanAnimator.controller";

    struct VariantSpec
    {
        public string name;
        public string fbxPath;
        public string textureFolder;
        public bool hideCartGear;

        public VariantSpec(string name, string fbxPath, string textureFolder, bool hideCartGear = false)
        {
            this.name = name;
            this.fbxPath = fbxPath;
            this.textureFolder = textureFolder;
            this.hideCartGear = hideCartGear;
        }
    }

    static readonly VariantSpec AttackTitanSpec = new VariantSpec(
        "AoTWA_AttackTitan",
        "Assets/Models/Titan Models/aotwa_attack_titan_by_o_dv89_o_dl6jt9w/AoTWA - Attack Titan/role_juren_ailun_skin.fbx",
        "Assets/Models/Titan Models/aotwa_attack_titan_by_o_dv89_o_dl6jt9w/AoTWA - Attack Titan"
    );

    static readonly VariantSpec[] ExtraVariants =
    {
        new VariantSpec("AoTWA_Bearded",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Bearded Titan/monster_wugoujuren_01_skin.fbx",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Bearded Titan"),
        new VariantSpec("AoTWA_Skinny",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Skinny Titan/monster_wugoujuren_02_skin.fbx",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Skinny Titan"),
        new VariantSpec("AoTWA_Fat",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Fat Titan/monster_wugoujuren_03_skin.fbx",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Fat Titan"),
        new VariantSpec("AoTWA_Muscular",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Muscular Titan/monster_wugoujuren_05@skin.fbx",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Muscular Titan"),
        new VariantSpec("AoTWA_BigHeaded",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Big Headed Titan/monster_wugoujuren_07_skin.fbx",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Big Headed Titan"),
        new VariantSpec("AoTWA_Smiling",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Smiling Titan/monster_wugoujuren_08_skin.fbx",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Smiling Titan"),
        new VariantSpec("AoTWA_Gluttonous",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Gluttonous Titan/monster_wugoujuren_11_skin.fbx",
            "Assets/Models/Titan Models/aotwa_titans_by_o_dv89_o_dl6jzh7/AoTWA - Titans/AoTWA - Gluttonous Titan"),
        new VariantSpec("AoTWA_Cart",
            "Assets/Models/Titan Models/aotwa_cart_titan_by_o_dv89_o_dl63idr/AoTWA - Cart Titan/role_chelijuren@skin.fbx",
            "Assets/Models/Titan Models/aotwa_cart_titan_by_o_dv89_o_dl63idr/AoTWA - Cart Titan",
            hideCartGear: true)
    };

    [MenuItem("Tools/AOT/Titan Modelleri/1. AoTWA Titan Varyantlarını Kur (7 Normal + Cart)")]
    public static void InstallExtraVariants()
    {
        EnsureFolder(OutputPrefabDir);
        EnsureFolder(OutputMaterialDir);

        int built = 0;
        for (int i = 0; i < ExtraVariants.Length; i++)
        {
            if (BuildVariantPrefab(ExtraVariants[i]))
                built++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[AOT AoTWA Installer] Tamamlandı: {built}/{ExtraVariants.Length} Titan varyant prefabı oluşturuldu ({OutputPrefabDir}).");
    }

    [MenuItem("Tools/AOT/Titan Modelleri/2. Attack Titan Modelini AoTWA ile Güncelle")]
    public static void UpdateAttackTitanModel()
    {
        EnsureFolder(OutputMaterialDir);

        if (!File.Exists(AttackTitanSpec.fbxPath))
        {
            Debug.LogError("[AOT AoTWA Installer] Attack Titan FBX bulunamadı: " + AttackTitanSpec.fbxPath);
            return;
        }

        ConfigureHumanoidImporter(AttackTitanSpec.fbxPath);
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(AttackTitanSpec.fbxPath);
        if (fbx == null)
        {
            Debug.LogError("[AOT AoTWA Installer] Attack Titan FBX yüklenemedi.");
            return;
        }

        // Back up the previous ErenTitan.prefab safely before replacing.
        if (File.Exists(AttackTitanPrefabPath) && !File.Exists(AttackTitanBackupPath))
        {
            AssetDatabase.CopyAsset(AttackTitanPrefabPath, AttackTitanBackupPath);
            Debug.Log("[AOT AoTWA Installer] Eski Attack Titan yedeklendi: " + AttackTitanBackupPath);
        }

        GameObject instance = PrefabUtility.InstantiatePrefab(fbx) as GameObject;
        if (instance == null)
            instance = UnityEngine.Object.Instantiate(fbx);

        instance.name = "ErenTitan";
        ApplyUrpMaterials(instance, AttackTitanSpec.name, AttackTitanSpec.textureFolder);

        // Preserve the existing AttackTitanAnimator.controller (keeps IsGrounded landing fix intact!).
        Animator anim = instance.GetComponentInChildren<Animator>(true);
        if (anim != null)
        {
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            RuntimeAnimatorController ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(AttackTitanControllerPath);
            if (ctrl != null)
                anim.runtimeAnimatorController = ctrl;
        }

        PrefabUtility.SaveAsPrefabAsset(instance, AttackTitanPrefabPath);
        UnityEngine.Object.DestroyImmediate(instance);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[AOT AoTWA Installer] Attack Titan AoTWA modeliyle güncellendi: " + AttackTitanPrefabPath + " (Mevcut Animator korundu).");
    }

    static bool BuildVariantPrefab(VariantSpec spec)
    {
        if (!File.Exists(spec.fbxPath))
        {
            Debug.LogWarning("[AOT AoTWA Installer] FBX bulunamadı, atlandı: " + spec.fbxPath);
            return false;
        }

        ConfigureHumanoidImporter(spec.fbxPath);
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(spec.fbxPath);
        if (fbx == null)
        {
            Debug.LogWarning("[AOT AoTWA Installer] FBX yüklenemedi: " + spec.fbxPath);
            return false;
        }

        GameObject instance = PrefabUtility.InstantiatePrefab(fbx) as GameObject;
        if (instance == null)
            instance = UnityEngine.Object.Instantiate(fbx);

        instance.name = spec.name;
        ApplyUrpMaterials(instance, spec.name, spec.textureFolder);

        if (spec.hideCartGear)
        {
            // Hide optional bunker/cannon/helmet meshes by default so Cart Titan reads cleanly as a crawler Titan.
            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                string rn = renderers[i].name.ToLowerInvariant();
                if (rn.Contains("cannon") || rn.Contains("gun") || rn.Contains("bunker") || rn.Contains("pao") || rn.Contains("weapon") || rn.Contains("helmet"))
                    renderers[i].gameObject.SetActive(false);
            }
        }

        Animator anim = instance.GetComponentInChildren<Animator>(true);
        if (anim != null)
        {
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }

        string outPath = $"{OutputPrefabDir}/{spec.name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(instance, outPath);
        UnityEngine.Object.DestroyImmediate(instance);
        return true;
    }

    static void ConfigureHumanoidImporter(string fbxPath)
    {
        // AoTWA Bearded FBX contains two nested nodes both named "monster_wugoujuren_01_battle",
        // which causes Unity's built-in FBX Humanoid Avatar builder to fail on import.
        // We import it as Generic and build a clean Humanoid Avatar asset on the deduplicated prefab hierarchy.
        if (fbxPath.Contains("monster_wugoujuren_01_skin.fbx"))
        {
            ModelImporter beardedImp = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (beardedImp != null && (beardedImp.animationType != ModelImporterAnimationType.Generic || beardedImp.avatarSetup != ModelImporterAvatarSetup.NoAvatar))
            {
                beardedImp.animationType = ModelImporterAnimationType.Generic;
                beardedImp.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                beardedImp.importAnimation = false;
                beardedImp.SaveAndReimport();
            }
            return;
        }

        ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null) return;

        bool dirty = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            dirty = true;
        }
        if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel)
        {
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            dirty = true;
        }
        if (importer.importAnimation)
        {
            importer.importAnimation = false;
            dirty = true;
        }
        // Prevent Mixamo Humanoid retargeting from stretching/thinning arms and twisting forearms sharply.
        HumanDescription hd = importer.humanDescription;
        if (Mathf.Abs(hd.armStretch) > 0.001f || Mathf.Abs(hd.legStretch) > 0.001f || hd.upperArmTwist < 0.45f || hd.lowerArmTwist < 0.45f)
        {
            hd.armStretch = 0f;
            hd.legStretch = 0f;
            hd.upperArmTwist = 0.5f;
            hd.lowerArmTwist = 0.5f;
            importer.humanDescription = hd;
            dirty = true;
        }
        if (dirty)
            importer.SaveAndReimport();
    }

    static void ApplyUrpMaterials(GameObject root, string variantName, string textureFolder)
    {
        Texture2D bodyTex = FindTexture(textureFolder, "body_texX", "body_tex");
        Texture2D faceTex = FindTexture(textureFolder, "face_texX", "face_tex", "head_texX", "head_tex");
        Texture2D hairTex = FindTexture(textureFolder, "hair_texX", "hair_tex");

        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material bodyMat = CreateOrUpdateMaterial($"{OutputMaterialDir}/{variantName}_Body.mat", urpLit, bodyTex);
        Material faceMat = CreateOrUpdateMaterial($"{OutputMaterialDir}/{variantName}_Face.mat", urpLit, faceTex != null ? faceTex : bodyTex);
        Material hairMat = CreateOrUpdateMaterial($"{OutputMaterialDir}/{variantName}_Hair.mat", urpLit, hairTex != null ? hairTex : bodyTex);

        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            Renderer r = renderers[i];
            Material[] srcMats = r.sharedMaterials;
            Material[] newMats = new Material[Mathf.Max(1, srcMats.Length)];
            for (int m = 0; m < newMats.Length; m++)
            {
                string matName = (srcMats != null && m < srcMats.Length && srcMats[m] != null)
                    ? srcMats[m].name.ToLowerInvariant()
                    : r.name.ToLowerInvariant();

                // Check face/head BEFORE hair and do NOT use bare Contains("fa") because "face" contains "fa"!
                if (matName.Contains("face") || matName.Contains("head") || matName.Contains("yan") || matName.Contains("eye") || matName.Contains("mouth") || matName.Contains("teeth") || matName.Contains("lian"))
                    newMats[m] = faceMat;
                else if (matName.Contains("hair") || matName.Contains("toufa") || matName.Contains("_fa") || matName.EndsWith("fa"))
                    newMats[m] = hairMat;
                else
                    newMats[m] = bodyMat;
            }
            r.sharedMaterials = newMats;
        }
    }

    static Texture2D FindTexture(string folder, params string[] substrings)
    {
        if (!Directory.Exists(folder)) return null;
        string[] files = Directory.GetFiles(folder, "*.png", SearchOption.TopDirectoryOnly);
        for (int s = 0; s < substrings.Length; s++)
        {
            string key = substrings[s].ToLowerInvariant();
            for (int f = 0; f < files.Length; f++)
            {
                string fn = Path.GetFileNameWithoutExtension(files[f]).ToLowerInvariant();
                if (fn.Contains(key))
                {
                    string assetPath = files[f].Replace('\\', '/');
                    return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
                }
            }
        }
        return null;
    }

    static Material CreateOrUpdateMaterial(string assetPath, Shader shader, Texture2D albedo)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, assetPath);
        }
        else if (mat.shader != shader)
        {
            mat.shader = shader;
        }

        if (albedo != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", albedo);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", albedo);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.2f);
        if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);
        mat.enableInstancing = true;
        EditorUtility.SetDirty(mat);
        return mat;
    }

    const string Titan1FbxPath = "Assets/Titans/Titan1.fbx";
    const string TitanIdleFbxPath = "Assets/Titans/TitanIdle.fbx";
    const string TitanWalkFbxPath = "Assets/Titans/Strut Walking.fbx";
    const string TitanPunchLeftFbxPath = "Assets/Titans/PunchingLeft.fbx";
    const string TitanPunchRightFbxPath = "Assets/Titans/PunchingRight.fbx";
    const string AoTwaControllerPath = "Assets/Titans/AoTWA_TitanAnimator.controller";

    [MenuItem("Tools/AOT/Titan Modelleri/3. Animasyonları ve Titan Prefablarını Hazırla (7 Normal + Cart)")]
    public static void BuildGameplayReadyVariants()
    {
        EnsureFolder(OutputPrefabDir);
        EnsureFolder(OutputMaterialDir);

        // 1. Convert existing Mixamo Titan animation clips to Humanoid using EACH clip's own skeleton
        // (CreateFromThisModel) so Unity generates full bone mappings instead of copying an empty Titan1 avatar.
        AnimationClip idleClip = LoadHumanoidClip(TitanIdleFbxPath, null, loop: true);
        AnimationClip walkClip = LoadHumanoidClip(TitanWalkFbxPath, null, loop: true);
        AnimationClip punchLeftClip = LoadHumanoidClip(TitanPunchLeftFbxPath, null, loop: false);
        AnimationClip punchRightClip = LoadHumanoidClip(TitanPunchRightFbxPath, null, loop: false);
        Debug.Log($"[AOT AoTWA Installer] Klipler: Idle={(idleClip != null ? idleClip.name : "NULL")} | Walk={(walkClip != null ? walkClip.name : "NULL")} | PunchL={(punchLeftClip != null ? punchLeftClip.name : "NULL")} | PunchR={(punchRightClip != null ? punchRightClip.name : "NULL")}");

        // 2. Build a clean Humanoid AnimatorController (leaves original TitanAnimator.controller untouched as backup!).
        RuntimeAnimatorController ctrl = CreateOrUpdateAoTwaController(idleClip, walkClip, punchLeftClip, punchRightClip);
        if (ctrl == null)
        {
            Debug.LogError("[AOT AoTWA Installer] AoTWA_TitanAnimator.controller oluşturulamadı.");
            return;
        }

        // 3. Rebuild all 8 prefabs as full gameplay-ready Titan prefabs.
        int built = 0;
        for (int i = 0; i < ExtraVariants.Length; i++)
        {
            if (BuildGameplayVariantPrefab(ExtraVariants[i], ctrl))
                built++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[AOT AoTWA Installer] Tamamlandı: {built}/{ExtraVariants.Length} oynanabilir Titan prefabı ve Humanoid animasyon kontrolcüsü hazırlandı ({AoTwaControllerPath}).");
    }

    static bool BuildGameplayVariantPrefab(VariantSpec spec, RuntimeAnimatorController ctrl)
    {
        bool isCart = spec.name == "AoTWA_Cart";
        string prefabPath = $"{OutputPrefabDir}/{spec.name}.prefab";
        if (!File.Exists(spec.fbxPath))
        {
            Debug.LogWarning("[AOT AoTWA Installer] FBX bulunamadı, atlandı: " + spec.fbxPath);
            return false;
        }

        ConfigureHumanoidImporter(spec.fbxPath);
        GameObject fbx = AssetDatabase.LoadAssetAtPath<GameObject>(spec.fbxPath);
        if (fbx == null)
        {
            Debug.LogWarning("[AOT AoTWA Installer] FBX yüklenemedi: " + spec.fbxPath);
            return false;
        }

        // Root wrapper keeps CharacterController/NetworkTransform/Scale clean and grounded at Y=0.
        GameObject root = new GameObject(spec.name);
        root.transform.position = Vector3.zero;
        root.transform.rotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        GameObject visual = PrefabUtility.InstantiatePrefab(fbx) as GameObject;
        if (visual == null)
            visual = UnityEngine.Object.Instantiate(fbx);
        visual.name = "Model";
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;

        ApplyUrpMaterials(visual, spec.name, spec.textureFolder);

        if (spec.hideCartGear)
        {
            Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                string rn = renderers[i].name.ToLowerInvariant();
                if (rn.Contains("cannon") || rn.Contains("gun") || rn.Contains("bunker") || rn.Contains("pao") || rn.Contains("weapon") || rn.Contains("helmet"))
                    renderers[i].gameObject.SetActive(false);
            }
        }

        // Normalize visual height cleanly and keep feet grounded at Y=0 (do NOT offset by negative T-pose bounds!).
        float targetHeight = isCart ? 4.2f : 8.8f;
        float currentHeight = MeasureRendererHeight(visual, out _);
        if (currentHeight < 0.05f)
            currentHeight = MeasureMeshOrBoneHeight(visual, out _);
        if (currentHeight > 0.001f)
        {
            float scaleFactor = targetHeight / currentHeight;
            visual.transform.localScale = visual.transform.localScale * scaleFactor;
            visual.transform.localPosition = Vector3.zero;
            Debug.Log($"[AOT AoTWA Installer] Ölçek: {spec.name} | RawBoy={currentHeight:F4}m | Scale={scaleFactor:F2}x | HedefBoy={targetHeight:F1}m");
        }
        else
        {
            Debug.LogWarning($"[AOT AoTWA Installer] Boy ölçülemedi: {spec.name} — varsayılan ölçek korundu!");
        }

        Animator anim = visual.GetComponentInChildren<Animator>(true);
        if (anim == null && spec.fbxPath.Contains("monster_wugoujuren_01_skin.fbx"))
            anim = visual.AddComponent<Animator>();
        bool avatarValid = false;
        Transform neckBone = null;
        Transform headBone = null;
        if (anim != null)
        {
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            anim.runtimeAnimatorController = ctrl;
            avatarValid = anim.isHuman && anim.avatar != null && anim.avatar.isValid;
            if (!avatarValid && spec.fbxPath.Contains("monster_wugoujuren_01_skin.fbx"))
            {
                Avatar rebuilt = BuildDeduplicatedHumanoidAvatar(visual, spec.name);
                if (rebuilt != null && rebuilt.isValid)
                {
                    anim.avatar = rebuilt;
                    avatarValid = anim.isHuman && anim.avatar != null && anim.avatar.isValid;
                }
            }
            if (avatarValid)
            {
                neckBone = anim.GetBoneTransform(HumanBodyBones.Neck);
                headBone = anim.GetBoneTransform(HumanBodyBones.Head);

                // Guard against uninitialized SkinnedMeshRenderer bounds producing giant titans (e.g. Fat/Skinny at 30-50m).
                if (!isCart)
                {
                    float refY = neckBone != null ? neckBone.position.y : (headBone != null ? headBone.position.y * 0.92f : 0f);
                    float targetNeckY = targetHeight * 0.76f; // ~6.7m for 8.8m normal titan
                    if (refY > targetHeight * 1.05f || (refY > 0.01f && refY < targetHeight * 0.45f))
                    {
                        float fixFactor = targetNeckY / refY;
                        visual.transform.localScale = visual.transform.localScale * fixFactor;
                        visual.transform.localPosition = Vector3.zero;
                        Debug.Log($"[AOT AoTWA Installer] İskelet boy düzeltmesi: {spec.name} | EskiNeckY={refY:F2}m -> Fix={fixFactor:F3}x | YeniScale={visual.transform.localScale.y:F2}");
                    }
                }
            }
        }

        // Create NapePoint placed accurately behind neck/head, with height sanity guard.
        GameObject napeGo = new GameObject("NapePoint");
        napeGo.transform.SetParent(root.transform, false);
        float minSensibleNapeY = isCart ? 1.2f : 4.5f;
        if (neckBone != null && neckBone.position.y >= minSensibleNapeY)
            napeGo.transform.position = neckBone.position - root.transform.forward * (isCart ? 0.35f : 0.45f) + Vector3.up * 0.08f;
        else if (headBone != null && headBone.position.y >= minSensibleNapeY)
            napeGo.transform.position = headBone.position - root.transform.forward * (isCart ? 0.4f : 0.5f) - Vector3.up * 0.25f;
        else
            napeGo.transform.localPosition = isCart ? new Vector3(0f, 2.5f, 0.2f) : new Vector3(0f, targetHeight * 0.78f, -0.5f);

        // Physics & AI components (matching AOTBasicTitan).
        CharacterController cc = root.AddComponent<CharacterController>();
        cc.center = new Vector3(0f, targetHeight * 0.48f, 0f);
        cc.radius = isCart ? 0.9f : 0.6f;
        cc.height = targetHeight * 0.96f;
        cc.skinWidth = 0.04f;
        cc.stepOffset = 0.3f;
        cc.slopeLimit = 45f;

        CapsuleCollider bodyCol = root.AddComponent<CapsuleCollider>();
        bodyCol.center = new Vector3(0f, targetHeight * 0.48f, 0f);
        bodyCol.radius = isCart ? 0.85f : 0.55f;
        bodyCol.height = targetHeight * 0.96f;

        TitanAI ai = root.AddComponent<TitanAI>();
        ai.animator = anim;
        ai.walkingParameter = "IsWalking";
        ai.leftPunchTrigger = "LeftPunch";
        ai.rightPunchTrigger = "RightPunch";
        ai.isCartTitan = isCart;
        if (isCart)
        {
            ai.detectionRange = 46f;
            ai.attackDistance = 2.8f;
            ai.cartLungeCooldown = 32f;
            ai.cartLungeMinRange = 5.5f;
            ai.cartLungeMaxRange = 20f;
            ai.cartLungeChancePerSecond = 0.28f;
        }

        TitanHealth health = root.AddComponent<TitanHealth>();
        health.maxHealth = 3;
        health.napePoint = napeGo.transform;
        health.barHeight = isCart ? 4.4f : (targetHeight + 0.9f);
        health.barWidth = 1.5f;
        health.barOffset = new Vector3(0f, 0.4f, -0.2f);
        health.flashDuration = 0.4f;

        // Multiplayer components (matching AOTBasicTitan).
        var netObj = root.AddComponent<Unity.Netcode.NetworkObject>();
        var netTransform = root.AddComponent<Unity.Netcode.Components.NetworkTransform>();
        netTransform.SyncScaleX = false;
        netTransform.SyncScaleY = false;
        netTransform.SyncScaleZ = false;
        netTransform.Interpolate = true;
        var netTitan = root.AddComponent<AOTNetworkTitan>();
        netTitan.titanHealth = health;
        netTitan.titanAi = ai;

        if (isCart && anim != null)
        {
            var crawler = anim.gameObject.AddComponent<TitanCartCrawlerIK>();
            crawler.Initialize(health);
        }

        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        Debug.Log($"[AOT AoTWA Installer] Hazır: {spec.name} | HedefBoy={targetHeight:F1}m | HumanoidValid={avatarValid} | Neck={(neckBone != null ? neckBone.name : "yok")} | Cart={isCart}");
        return true;
    }

    [MenuItem("Tools/AOT/AoTWA/Fix Bearded Titan Avatar")]
    public static void FixBeardedTitanAvatarMenu()
    {
        RuntimeAnimatorController ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Titans/AoTWA_TitanAnimator.controller");
        for (int i = 0; i < ExtraVariants.Length; i++)
        {
            if (ExtraVariants[i].name == "AoTWA_Bearded")
            {
                ConfigureHumanoidImporter(ExtraVariants[i].fbxPath);
                BuildGameplayVariantPrefab(ExtraVariants[i], ctrl);
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
                return;
            }
        }
    }

    static Avatar BuildDeduplicatedHumanoidAvatar(GameObject visual, string variantName)
    {
        if (visual == null) return null;

        if (PrefabUtility.IsPartOfPrefabInstance(visual))
            PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

        // Rename any duplicate transform names (specifically Bearded Titan's nested monster_wugoujuren_01_battle)
        // so every bone/node has a unique name for AvatarBuilder.BuildHumanAvatar.
        var usedNames = new System.Collections.Generic.HashSet<string>();
        Transform[] all = visual.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            Transform t = all[i];
            if (t == null) continue;
            string n = t.name;
            if (!usedNames.Add(n))
            {
                int suffix = 1;
                string unique;
                do { unique = n + "_dup" + suffix++; } while (!usedNames.Add(unique));
                t.name = unique;
            }
        }

        // Build HumanBone mapping for AoTWA Bip001 rig.
        var map = new (string humanName, string boneName)[]
        {
            ("Hips", "Bip001 Pelvis"),
            ("Spine", "Bip001 Spine"),
            ("Chest", "Bip001 Spine1"),
            ("Neck", "Bip001 Neck"),
            ("Head", "Bip001 Head"),
            ("LeftShoulder", "Bip001 L Clavicle"),
            ("LeftUpperArm", "Bip001 L UpperArm"),
            ("LeftLowerArm", "Bip001 L Forearm"),
            ("LeftHand", "Bip001 L Hand"),
            ("RightShoulder", "Bip001 R Clavicle"),
            ("RightUpperArm", "Bip001 R UpperArm"),
            ("RightLowerArm", "Bip001 R Forearm"),
            ("RightHand", "Bip001 R Hand"),
            ("LeftUpperLeg", "Bip001 L Thigh"),
            ("LeftLowerLeg", "Bip001 L Calf"),
            ("LeftFoot", "Bip001 L Foot"),
            ("LeftToes", "Bip001 L Toe0"),
            ("RightUpperLeg", "Bip001 R Thigh"),
            ("RightLowerLeg", "Bip001 R Calf"),
            ("RightFoot", "Bip001 R Foot"),
            ("RightToes", "Bip001 R Toe0"),
        };

        // Build the Avatar from a temporary unscaled T-posed clone so Unity never bakes
        // the FBX's hunched/bent rest pose into Humanoid shoulder/arm retargeting (which
        // otherwise twists Bearded Titan's arms backward behind its lower back).
        GameObject poseClone = UnityEngine.Object.Instantiate(visual);
        poseClone.name = visual.name;
        poseClone.transform.SetParent(null, false);
        poseClone.transform.localPosition = Vector3.zero;
        poseClone.transform.localRotation = Quaternion.identity;
        poseClone.transform.localScale = Vector3.one;

        var cloneByName = new System.Collections.Generic.Dictionary<string, Transform>();
        Transform[] cloneAll = poseClone.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < cloneAll.Length; i++)
        {
            if (cloneAll[i] != null && !cloneByName.ContainsKey(cloneAll[i].name))
                cloneByName[cloneAll[i].name] = cloneAll[i];
        }

        // Remove any nested Animator on the clone before AvatarBuilder runs.
        Animator cloneAnim = poseClone.GetComponent<Animator>();
        if (cloneAnim != null) UnityEngine.Object.DestroyImmediate(cloneAnim);

        // 1. Align the torso/spine chain upright (Vector3.up) BEFORE arms/legs so the
        //    baked Humanoid Avatar has zero forward/side lean in Walking, Idle, and Punch clips.
        AlignBoneChain(cloneByName, "Bip001 Pelvis", "Bip001 Spine", Vector3.up);
        AlignBoneChain(cloneByName, "Bip001 Spine", "Bip001 Spine1", Vector3.up);
        AlignBoneChain(cloneByName, "Bip001 Spine1", "Bip001 Spine2", Vector3.up);
        AlignBoneChain(cloneByName, "Bip001 Spine2", "Bip001 Neck", Vector3.up);
        AlignBoneChain(cloneByName, "Bip001 Neck", "Bip001 Head", Vector3.up);

        // 2. Rotate Bip001 around world Y so the character's right side (L Thigh -> R Thigh)
        //    points strictly along +X and the character faces +Z for Unity AvatarBuilder.
        Vector3 charRight = Vector3.right;
        if (cloneByName.TryGetValue("Bip001 L Thigh", out Transform lThighPose) &&
            cloneByName.TryGetValue("Bip001 R Thigh", out Transform rThighPose))
        {
            Vector3 hipDir = rThighPose.position - lThighPose.position;
            hipDir.y = 0f;
            if (hipDir.sqrMagnitude > 0.0001f)
                charRight = hipDir.normalized;
        }
        else if (cloneByName.TryGetValue("Bip001 L UpperArm", out Transform lArmPose) &&
                 cloneByName.TryGetValue("Bip001 R UpperArm", out Transform rArmPose))
        {
            Vector3 shoulderDir = rArmPose.position - lArmPose.position;
            shoulderDir.y = 0f;
            if (shoulderDir.sqrMagnitude > 0.0001f)
                charRight = shoulderDir.normalized;
        }

        if (cloneByName.TryGetValue("Bip001", out Transform bipRoot) && bipRoot != null)
        {
            float yawFix = Vector3.SignedAngle(charRight, Vector3.right, Vector3.up);
            if (Mathf.Abs(yawFix) > 0.5f)
            {
                bipRoot.rotation = Quaternion.AngleAxis(yawFix, Vector3.up) * bipRoot.rotation;
                charRight = Vector3.right;
            }
        }

        // 3. Force a clean horizontal T-pose on both arms and straight vertical legs facing +Z.
        AlignBoneChain(cloneByName, "Bip001 L UpperArm", "Bip001 L Forearm", -charRight);
        AlignBoneChain(cloneByName, "Bip001 L Forearm", "Bip001 L Hand", -charRight);
        AlignBoneChain(cloneByName, "Bip001 R UpperArm", "Bip001 R Forearm", charRight);
        AlignBoneChain(cloneByName, "Bip001 R Forearm", "Bip001 R Hand", charRight);
        AlignBoneChain(cloneByName, "Bip001 L Thigh", "Bip001 L Calf", Vector3.down);
        AlignBoneChain(cloneByName, "Bip001 L Calf", "Bip001 L Foot", Vector3.down);
        AlignBoneChain(cloneByName, "Bip001 R Thigh", "Bip001 R Calf", Vector3.down);
        AlignBoneChain(cloneByName, "Bip001 R Calf", "Bip001 R Foot", Vector3.down);

        var humanBones = new System.Collections.Generic.List<HumanBone>();
        for (int i = 0; i < map.Length; i++)
        {
            if (cloneByName.ContainsKey(map[i].boneName))
            {
                HumanBone hb = new HumanBone
                {
                    humanName = map[i].humanName,
                    boneName = map[i].boneName,
                    limit = new HumanLimit { useDefaultValues = true }
                };
                humanBones.Add(hb);
            }
        }

        var skeletonBones = new System.Collections.Generic.List<SkeletonBone>(cloneAll.Length);
        for (int i = 0; i < cloneAll.Length; i++)
        {
            Transform t = cloneAll[i];
            if (t == null) continue;
            skeletonBones.Add(new SkeletonBone
            {
                name = t.name,
                position = t.localPosition,
                rotation = t.localRotation,
                scale = t.localScale
            });
        }

        HumanDescription hd = new HumanDescription
        {
            human = humanBones.ToArray(),
            skeleton = skeletonBones.ToArray(),
            upperArmTwist = 0.5f,
            lowerArmTwist = 0.5f,
            upperLegTwist = 0.5f,
            lowerLegTwist = 0.5f,
            armStretch = 0f,
            legStretch = 0f,
            feetSpacing = 0f,
            hasTranslationDoF = false
        };

        Avatar avatar = AvatarBuilder.BuildHumanAvatar(poseClone, hd);
        UnityEngine.Object.DestroyImmediate(poseClone);
        if (avatar == null || !avatar.isValid)
        {
            Debug.LogWarning($"[AOT AoTWA Installer] Deduplicated Humanoid avatar oluşturulamadı: {variantName}");
            return null;
        }

        avatar.name = variantName + "_Avatar";
        string avatarPath = $"{OutputPrefabDir}/{variantName}_Avatar.asset";
        AssetDatabase.DeleteAsset(avatarPath);
        AssetDatabase.CreateAsset(avatar, avatarPath);
        Debug.Log($"[AOT AoTWA Installer] Temiz T-Pose Humanoid Avatar oluşturuldu: {avatarPath}");
        return AssetDatabase.LoadAssetAtPath<Avatar>(avatarPath);
    }

    static void AlignBoneChain(System.Collections.Generic.Dictionary<string, Transform> byName, string boneName, string childName, Vector3 targetWorldDir)
    {
        if (!byName.TryGetValue(boneName, out Transform bone) || !byName.TryGetValue(childName, out Transform child))
            return;
        if (bone == null || child == null) return;
        Vector3 curDir = child.position - bone.position;
        if (curDir.sqrMagnitude < 0.000001f) return;
        Quaternion delta = Quaternion.FromToRotation(curDir.normalized, targetWorldDir.normalized);
        bone.rotation = delta * bone.rotation;
    }

    static float MeasureRendererHeight(GameObject root, out float minY)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(false);
        bool hasBounds = false;
        Bounds b = default;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null || !renderers[i].enabled) continue;
            if (!hasBounds) { b = renderers[i].bounds; hasBounds = true; }
            else b.Encapsulate(renderers[i].bounds);
        }
        if (!hasBounds) { minY = 0f; return 0f; }
        minY = b.min.y;
        return b.size.y;
    }

    static float MeasureMeshOrBoneHeight(GameObject root, out float minY)
    {
        // Fallback for SkinnedMeshRenderers whose world bounds are still tiny/uninitialized in prefab staging.
        float lowest = float.MaxValue;
        float highest = float.MinValue;

        SkinnedMeshRenderer[] skins = root.GetComponentsInChildren<SkinnedMeshRenderer>(false);
        for (int i = 0; i < skins.Length; i++)
        {
            var s = skins[i];
            if (s == null || s.sharedMesh == null) continue;
            Bounds mb = s.sharedMesh.bounds;
            Transform t = s.transform;
            Vector3 c = t.TransformPoint(mb.center);
            float halfY = Mathf.Abs(mb.extents.y * t.lossyScale.y);
            if (c.y - halfY < lowest) lowest = c.y - halfY;
            if (c.y + halfY > highest) highest = c.y + halfY;
        }

        if (lowest < highest)
        {
            minY = lowest;
            return highest - lowest;
        }

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == null) continue;
            float y = all[i].position.y;
            if (y < lowest) lowest = y;
            if (y > highest) highest = y;
        }
        if (lowest < highest)
        {
            minY = lowest;
            return highest - lowest;
        }

        minY = 0f;
        return 0f;
    }

    static Avatar EnsureHumanoidAndGetAvatar(string fbxPath, Avatar copyFrom)
    {
        if (!File.Exists(fbxPath)) return null;
        ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null) return null;

        bool dirty = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            dirty = true;
        }
        var targetSetup = copyFrom != null ? ModelImporterAvatarSetup.CopyFromOther : ModelImporterAvatarSetup.CreateFromThisModel;
        if (importer.avatarSetup != targetSetup)
        {
            importer.avatarSetup = targetSetup;
            dirty = true;
        }
        if (copyFrom != null && importer.sourceAvatar != copyFrom)
        {
            importer.sourceAvatar = copyFrom;
            dirty = true;
        }
        if (dirty) importer.SaveAndReimport();

        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is Avatar av && av.isValid)
                return av;
        }
        return null;
    }

    static AnimationClip LoadHumanoidClip(string fbxPath, Avatar copyFrom, bool loop)
    {
        if (!File.Exists(fbxPath)) return null;
        ModelImporter importer = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
        if (importer == null) return null;

        bool dirty = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            dirty = true;
        }
        if (!importer.importAnimation)
        {
            importer.importAnimation = true;
            dirty = true;
        }
        if (copyFrom != null)
        {
            if (importer.avatarSetup != ModelImporterAvatarSetup.CopyFromOther) { importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; dirty = true; }
            if (importer.sourceAvatar != copyFrom) { importer.sourceAvatar = copyFrom; dirty = true; }
        }
        else
        {
            if (importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel) { importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; dirty = true; }
            if (importer.sourceAvatar != null) { importer.sourceAvatar = null; dirty = true; }
        }

        // Match AoTWA Humanoid importer twist/stretch settings on the Mixamo clips too so arms don't pinch/twist.
        HumanDescription hd = importer.humanDescription;
        if (Mathf.Abs(hd.armStretch) > 0.001f || Mathf.Abs(hd.legStretch) > 0.001f || hd.upperArmTwist < 0.45f || hd.lowerArmTwist < 0.45f)
        {
            hd.armStretch = 0f;
            hd.legStretch = 0f;
            hd.upperArmTwist = 0.5f;
            hd.lowerArmTwist = 0.5f;
            importer.humanDescription = hd;
            dirty = true;
        }

        if (dirty) importer.SaveAndReimport();

        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
        if (clips != null && clips.Length > 0)
        {
            bool clipDirty = false;
            var c = clips[0];
            if (c.loopTime != loop) { c.loopTime = loop; clipDirty = true; }
            if (c.loopPose != loop) { c.loopPose = loop; clipDirty = true; }
            if (!c.lockRootRotation) { c.lockRootRotation = true; clipDirty = true; }
            if (!c.lockRootPositionXZ) { c.lockRootPositionXZ = true; clipDirty = true; }
            if (!c.lockRootHeightY) { c.lockRootHeightY = true; clipDirty = true; }
            if (!c.keepOriginalOrientation) { c.keepOriginalOrientation = true; clipDirty = true; }
            if (c.keepOriginalPositionY) { c.keepOriginalPositionY = false; clipDirty = true; }
            if (!c.keepOriginalPositionXZ) { c.keepOriginalPositionXZ = true; clipDirty = true; }
            if (!c.heightFromFeet) { c.heightFromFeet = true; clipDirty = true; }
            if (clipDirty)
            {
                clips[0] = c;
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
        }

        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        for (int i = 0; i < assets.Length; i++)
        {
            if (assets[i] is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                return clip;
        }
        return null;
    }

    static RuntimeAnimatorController CreateOrUpdateAoTwaController(
        AnimationClip idleClip,
        AnimationClip walkClip,
        AnimationClip punchLeftClip,
        AnimationClip punchRightClip)
    {
        if (File.Exists(AoTwaControllerPath))
            AssetDatabase.DeleteAsset(AoTwaControllerPath);

        var controller = UnityEditor.Animations.AnimatorController.CreateAnimatorControllerAtPath(AoTwaControllerPath);
        controller.AddParameter("IsWalking", AnimatorControllerParameterType.Bool);
        controller.AddParameter("LeftPunch", AnimatorControllerParameterType.Trigger);
        controller.AddParameter("RightPunch", AnimatorControllerParameterType.Trigger);

        var sm = controller.layers[0].stateMachine;
        var idle = sm.AddState("Idle");
        idle.motion = idleClip;
        sm.defaultState = idle;

        var walking = sm.AddState("Walking");
        walking.motion = walkClip;

        var punchL = sm.AddState("PunchLeft");
        punchL.motion = punchLeftClip;

        var punchR = sm.AddState("PunchRight");
        punchR.motion = punchRightClip;

        var toWalk = idle.AddTransition(walking);
        toWalk.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "IsWalking");
        toWalk.hasExitTime = false;
        toWalk.duration = 0.25f;

        var toIdle = walking.AddTransition(idle);
        toIdle.AddCondition(UnityEditor.Animations.AnimatorConditionMode.IfNot, 0f, "IsWalking");
        toIdle.hasExitTime = false;
        toIdle.duration = 0.25f;

        var toPunchL = idle.AddTransition(punchL);
        toPunchL.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "LeftPunch");
        toPunchL.hasExitTime = false;
        toPunchL.duration = 0.15f;

        var toPunchR = idle.AddTransition(punchR);
        toPunchR.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "RightPunch");
        toPunchR.hasExitTime = false;
        toPunchR.duration = 0.15f;

        var walkToPunchL = walking.AddTransition(punchL);
        walkToPunchL.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "LeftPunch");
        walkToPunchL.hasExitTime = false;
        walkToPunchL.duration = 0.15f;

        var walkToPunchR = walking.AddTransition(punchR);
        walkToPunchR.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "RightPunch");
        walkToPunchR.hasExitTime = false;
        walkToPunchR.duration = 0.15f;

        var punchLToWalk = punchL.AddTransition(walking);
        punchLToWalk.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "IsWalking");
        punchLToWalk.hasExitTime = true;
        punchLToWalk.exitTime = 0.90f;
        punchLToWalk.duration = 0.20f;

        var punchRToWalk = punchR.AddTransition(walking);
        punchRToWalk.AddCondition(UnityEditor.Animations.AnimatorConditionMode.If, 0f, "IsWalking");
        punchRToWalk.hasExitTime = true;
        punchRToWalk.exitTime = 0.90f;
        punchRToWalk.duration = 0.20f;

        var fromPunchL = punchL.AddTransition(idle);
        fromPunchL.hasExitTime = true;
        fromPunchL.exitTime = 0.95f;
        fromPunchL.duration = 0.20f;

        var fromPunchR = punchR.AddTransition(idle);
        fromPunchR.hasExitTime = true;
        fromPunchR.exitTime = 0.95f;
        fromPunchR.duration = 0.20f;

        EditorUtility.SetDirty(controller);
        return controller;
    }

    static void EnsureFolder(string assetFolder)
    {
        if (AssetDatabase.IsValidFolder(assetFolder)) return;
        string[] parts = assetFolder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
#endif
