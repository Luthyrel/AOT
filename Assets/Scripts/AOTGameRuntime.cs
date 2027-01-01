using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>Connects the existing Eren, ODM and Titan components to the mission flow.</summary>
public sealed class AOTGameRuntime : MonoBehaviour
{
    enum Page { Main, Missions, Party, Equipment, SkillTree, Family, Market, Inventory, Settings, Stats, Profile, Leaderboards, Results }

    // Family Spin UI state
    private bool familySpinning;
    private float familySpinStartTime;
    private float familySpinDuration = 3.2f;
    private AOTFamilyId familySpinTarget = AOTFamilyId.None;
    private AOTFamilyId familySpinDisplay = AOTFamilyId.None;
    private bool familySpinWasNew;
    private float familyNextRollTick;
    private bool familyHasResult;
    private float familyCollectionScrollY;
    private AOTFamilyId familySpinPrevSelected = AOTFamilyId.None;
    private int familySpinPrevOwnedCount;

    // Market & Inventory UI state
    private AOTCosmeticItem marketLastItem;
    private bool marketLastWasDuplicate;
    private int marketLastRefund;
    private string marketFeedback = string.Empty;
    private float marketFeedbackUntil;
    private string selectedInventoryItemId = "gas_white";
    private bool selectedInventoryIsCrate;
    private AOTCrateType selectedInventoryCrateType;
    private bool showCrateBuyPrompt;
    private AOTCrateType pendingOpenCrateType;
    private bool crateAnimating;
    private bool crateResultVisible;
    private float crateAnimStartTime;
    private const float CrateAnimDuration = 3.2f;
    private const int CrateStripCount = 34;
    private const int CrateWinnerIndex = 27;
    private readonly List<AOTCosmeticItem> crateStrip = new List<AOTCosmeticItem>(CrateStripCount);
    private AOTCrateType activeCrateAnimType;
    private bool showCrateContents;
    private AOTCrateType inspectCrateType;
    static AOTGameRuntime instance;
    public static bool IsRunning => instance != null;
    public static bool IsMenuOpen => instance != null && instance.menuScene;
    public static bool IsPerformanceMode => instance != null && instance.performanceMode;

    public static void RefreshAudioSettings()
    {
        AOTAudioSettings.Apply();
        if (instance == null) return;
        if (instance.musicSource != null)
            instance.musicSource.volume = AOTAudioSettings.Music;
        if (instance.ambienceSource != null)
            instance.ambienceSource.volume = 0.1f * AOTAudioSettings.Effects;
    }

    TitanPlayerController player;
    TitanODMController odm;
    Page page = Page.Main;
    AOTMissionRank selectedRank;
    bool menuScene;
    bool sceneReady;
    bool resultShown;
    bool missionSuccess;
    int missionReward;
    bool waitingForKey;
    int rebindArmedFrame = -1;
    bool showQuitConfirm;
    bool fullscreen;
    int resolutionIndex;
    TitanKeybinds.Action waitingAction;
    int qualityIndex;
    const string PerformanceModePrefKey = "AOT_PerformanceMode";
    const string RenderDistanceLevelPrefKey = "AOT_RenderDistanceLevel";
    const string ParticleQualityPrefKey = "AOT_ParticleQuality";
    const string ShadowQualityPrefKey = "AOT_ShadowQuality";
    const string MsaaLevelPrefKey = "AOT_MsaaLevel";
    const string TextureQualityPrefKey = "AOT_TextureQuality";
    const string RenderScaleLevelPrefKey = "AOT_RenderScaleLevel";

    public static readonly float[] RenderDistancePresets = { 60f, 110f, 180f, 280f, 450f };
    public static readonly float[] RenderScalePresets = { 0.65f, 0.75f, 0.85f, 1.0f };
    public static readonly int[] MsaaSamplePresets = { 1, 2, 4 };
    public static readonly string[] ParticleQualityLabels = { "Düşük", "Normal" };
    public static readonly string[] ShadowQualityLabels = { "Kapalı", "Düşük", "Orta", "Yüksek" };
    public static readonly string[] MsaaLevelLabels = { "Kapalı", "2×", "4×" };
    public static readonly string[] TextureQualityLabels = { "Düşük", "Orta", "Tam" };

    const int DefaultRenderDistanceLevel = 5;
    const int DefaultParticleQuality = 1;
    const int DefaultShadowQuality = 3;
    const int DefaultMsaaLevel = 1;
    const int DefaultTextureQuality = 2;
    const int DefaultRenderScaleLevel = 2; // 85% sweet spot

    static int renderDistanceLevel = DefaultRenderDistanceLevel;
    static int particleQualityLevel = DefaultParticleQuality;
    static int shadowQualityLevel = DefaultShadowQuality;
    static int msaaLevel = DefaultMsaaLevel;
    static int textureQualityLevel = DefaultTextureQuality;
    static int renderScaleLevel = DefaultRenderScaleLevel;

    public static int RenderDistanceLevel
    {
        get => Mathf.Clamp(renderDistanceLevel, 1, RenderDistancePresets.Length);
        set
        {
            renderDistanceLevel = Mathf.Clamp(value, 1, RenderDistancePresets.Length);
            PlayerPrefs.SetInt(RenderDistanceLevelPrefKey, renderDistanceLevel);
            PlayerPrefs.Save();
            if (instance != null) instance.ApplyRenderDistance();
        }
    }
    public static float CurrentRenderDistanceMeters => RenderDistancePresets[RenderDistanceLevel - 1];

    public static int ParticleQualityLevel
    {
        get => Mathf.Clamp(particleQualityLevel, 0, ParticleQualityLabels.Length - 1);
        set
        {
            particleQualityLevel = Mathf.Clamp(value, 0, ParticleQualityLabels.Length - 1);
            PlayerPrefs.SetInt(ParticleQualityPrefKey, particleQualityLevel);
            PlayerPrefs.Save();
            if (instance != null) instance.ApplyGraphicsSettings();
        }
    }
    public static bool IsLowParticles => ParticleQualityLevel == 0;

    public static int ShadowQualityLevel
    {
        get => Mathf.Clamp(shadowQualityLevel, 0, ShadowQualityLabels.Length - 1);
        set
        {
            shadowQualityLevel = Mathf.Clamp(value, 0, ShadowQualityLabels.Length - 1);
            PlayerPrefs.SetInt(ShadowQualityPrefKey, shadowQualityLevel);
            PlayerPrefs.Save();
            if (instance != null) instance.ApplyGraphicsSettings();
        }
    }

    public static int MsaaLevel
    {
        get => Mathf.Clamp(msaaLevel, 0, MsaaSamplePresets.Length - 1);
        set
        {
            msaaLevel = Mathf.Clamp(value, 0, MsaaSamplePresets.Length - 1);
            PlayerPrefs.SetInt(MsaaLevelPrefKey, msaaLevel);
            PlayerPrefs.Save();
            if (instance != null) instance.ApplyGraphicsSettings();
        }
    }

    public static int TextureQualityLevel
    {
        get => Mathf.Clamp(textureQualityLevel, 0, TextureQualityLabels.Length - 1);
        set
        {
            textureQualityLevel = Mathf.Clamp(value, 0, TextureQualityLabels.Length - 1);
            PlayerPrefs.SetInt(TextureQualityPrefKey, textureQualityLevel);
            PlayerPrefs.Save();
            if (instance != null) instance.ApplyGraphicsSettings();
        }
    }

    public static int RenderScaleLevel
    {
        get => Mathf.Clamp(renderScaleLevel, 0, RenderScalePresets.Length - 1);
        set
        {
            renderScaleLevel = Mathf.Clamp(value, 0, RenderScalePresets.Length - 1);
            PlayerPrefs.SetInt(RenderScaleLevelPrefKey, renderScaleLevel);
            PlayerPrefs.Save();
            if (instance != null) instance.ApplyGraphicsSettings();
        }
    }
    public static float CurrentRenderScale => RenderScalePresets[RenderScaleLevel];

    bool performanceMode;
    bool performanceModeApplied;
    bool hasPerformanceBaseline;
    UnityEngine.ShadowQuality baseShadows;
    float baseShadowDistance;
    UnityEngine.ShadowResolution baseShadowResolution;
    int baseShadowCascades;
    float baseLodBias;
    int baseTextureMipLimit;
    int basePixelLightCount;
    AnisotropicFiltering baseAnisotropicFiltering;
    bool baseSoftParticles;
    int baseParticleRaycastBudget;
    int baseAntiAliasing;
    UniversalRenderPipelineAsset cachedBaselineUrpAsset;
    float baseUrpShadowDistance;
    float baseUrpRenderScale;
    int baseUrpMsaaSampleCount;
    bool baseUrpSupportsOpaque;
    bool baseUrpSupportsDepth;
    Camera cachedBaselineCamera;
    float baseCameraFarClip;
    bool baseCameraAllowMsaa;
    bool baseCameraAllowHdr;
    GUIStyle titleStyle, headingStyle, bodyStyle, mutedStyle, buttonStyle, selectedButtonStyle, cardStyle, combatNoticeStyle;
    Texture2D darkTexture, panelTexture, buttonTexture, buttonHoverTexture, selectedTexture, goldTexture;
    AudioSource ambienceSource;
    AudioSource musicSource;
    AudioClip menuOpeningMusic;
    AudioClip gameplayMusic;
    long missionPresenceStartUnix;
    bool editingNickname;
    string nicknameDraft = string.Empty;
    bool showSlotPicker;
    AOTSkillId slotPickerSkillId;
    bool showResetConfirm;
    string skillTreeFeedback = string.Empty;
    float skillTreeFeedbackUntil;
    float skillTreeScrollY;
    AOTSkillId selectedSkillId = AOTSkillId.FastReload;
    AOTSkillId? hoveredSkillId;
    Texture2D nodeCircleFillTex, nodeCircleRingTex, nodeDiamondFillTex, nodeDiamondRingTex;

    static readonly AOTMissionRank[] Ranks = {
        AOTMissionRank.Easy, AOTMissionRank.Normal, AOTMissionRank.Hard,
        AOTMissionRank.Severe, AOTMissionRank.Aberrant
    };
    static readonly string[] RankLabels = { "EASY", "NORMAL", "HARD", "SEVERE", "ABERRANT" };
    static readonly TitanKeybinds.Action[] RebindActions = {
        TitanKeybinds.Action.Forward, TitanKeybinds.Action.Backward, TitanKeybinds.Action.Left,
        TitanKeybinds.Action.Right, TitanKeybinds.Action.Jump, TitanKeybinds.Action.LeftHook,
        TitanKeybinds.Action.RightHook, TitanKeybinds.Action.Attack, TitanKeybinds.Action.Reload
    };
    static readonly string[] RebindLabels = { "İleri", "Geri", "Sola", "Sağa", "Zıplama", "Sol kanca", "Sağ kanca", "Kılıç", "Manuel yenileme" };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindAnyObjectByType<AOTGameRuntime>() != null) return;
        new GameObject("AOT Game Runtime").AddComponent<AOTGameRuntime>();
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        AOTDiscordPresence.EnsureStarted(gameObject);
        AOTCloudProfileService.EnsureStarted();
        TitanKeybinds.Load();
        AOTProgression.ResumeSavedMissionSelection();
        selectedRank = AOTProgression.SelectedMission;
        qualityIndex = Mathf.Max(0, QualitySettings.GetQualityLevel());
        qualityIndex = Mathf.Clamp(PlayerPrefs.GetInt("AOT_QualityLevel", qualityIndex), 0,
            Mathf.Max(0, QualitySettings.names.Length - 1));
        if (QualitySettings.names.Length > 0) QualitySettings.SetQualityLevel(qualityIndex, true);
        CapturePerformanceBaseline(true);
        performanceMode = PlayerPrefs.GetInt(PerformanceModePrefKey, 0) != 0;
        renderDistanceLevel = Mathf.Clamp(PlayerPrefs.GetInt(RenderDistanceLevelPrefKey, DefaultRenderDistanceLevel), 1, RenderDistancePresets.Length);
        particleQualityLevel = Mathf.Clamp(PlayerPrefs.GetInt(ParticleQualityPrefKey, DefaultParticleQuality), 0, ParticleQualityLabels.Length - 1);
        shadowQualityLevel = Mathf.Clamp(PlayerPrefs.GetInt(ShadowQualityPrefKey, DefaultShadowQuality), 0, ShadowQualityLabels.Length - 1);
        msaaLevel = Mathf.Clamp(PlayerPrefs.GetInt(MsaaLevelPrefKey, DefaultMsaaLevel), 0, MsaaSamplePresets.Length - 1);
        textureQualityLevel = Mathf.Clamp(PlayerPrefs.GetInt(TextureQualityPrefKey, DefaultTextureQuality), 0, TextureQualityLabels.Length - 1);
        renderScaleLevel = Mathf.Clamp(PlayerPrefs.GetInt(RenderScaleLevelPrefKey, DefaultRenderScaleLevel), 0, RenderScalePresets.Length - 1);
        if (performanceMode)
            ApplyPerformanceMode(true);
        ApplyGraphicsSettings();
        AOTAudioSettings.Apply();
        fullscreen = PlayerPrefs.GetInt("AOT_Fullscreen", Screen.fullScreen ? 1 : 0) != 0;
        Screen.fullScreen = fullscreen;
        int savedWidth = PlayerPrefs.GetInt("AOT_ResolutionWidth", 0);
        int savedHeight = PlayerPrefs.GetInt("AOT_ResolutionHeight", 0);
        if (savedWidth > 0 && savedHeight > 0) Screen.SetResolution(savedWidth, savedHeight, fullscreen);
        resolutionIndex = FindCurrentResolutionIndex(Screen.width, Screen.height);
        BuildTextures();
        SceneManager.sceneLoaded += OnSceneLoaded;
        SetupMusic();
    }

    void Start() => OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);

    float nextRenderDistSyncTime;
    void LateUpdate()
    {
        if (Time.unscaledTime >= nextRenderDistSyncTime)
        {
            nextRenderDistSyncTime = Time.unscaledTime + 0.5f;
            ApplyRenderDistance();
        }
    }

    void OnApplicationQuit()
    {
        if (performanceModeApplied)
            ApplyPerformanceMode(false);
    }

    void OnDestroy()
    {
        if (performanceModeApplied)
            ApplyPerformanceMode(false);
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (instance == this) instance = null;
        DestroyTextures();
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        player = AOTMultiplayer.IsConnected ? AOTMultiplayer.LocalPlayer : null;
        if (player == null) player = FindAnyObjectByType<TitanPlayerController>();
        if (AOTMultiplayer.IsConnected) AOTMultiplayer.HideScenePlayerCopies();
        odm = player != null ? player.odmController : null;
        menuScene = scene.name == "AOTMenu" || player == null;
        sceneReady = player != null;
        if (performanceMode)
        {
            ApplyCameraPerformanceSettings(Camera.main, true);
            Resources.UnloadUnusedAssets();
        }
        ApplyRenderDistance();
        resultShown = false;
        if (AOTProgression.MissionActive)
            missionPresenceStartUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() -
                                       Mathf.FloorToInt(AOTProgression.MissionElapsed);
        UpdateDiscordPresence();

        if (!sceneReady)
        {
            page = Page.Main;
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetupAmbience(false);
            SetMusicForMenu(true);
            return;
        }

        // Pressing Play while ShiganshinaDistrict is open in the Editor must
        // present the menu; only Deploy from Missions may begin a mission.
        if (!AOTProgression.MissionActive)
        {
            menuScene = true;
            page = Page.Main;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            SetupAmbience(false);
            SetMusicForMenu(true);
            return;
        }

        menuScene = false;
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;

        if (odm == null) odm = player.GetComponent<TitanODMController>();
        player.currentHealth = player.maxHealth;
        player.isDead = false;
        player.mouseSensitivity = PlayerPrefs.GetFloat("TitanMouseSensitivity", player.mouseSensitivity);
        if (odm != null) odm.ResetMissionGas();
        if (player != null && player.GetComponent<AOTSkillEffects>() == null)
            player.gameObject.AddComponent<AOTSkillEffects>();

        ConfigureTitans(scene.name);
        if (scene.name == "ShiganshinaDistrict")
        {
            AOTSupplyStation.EnsureInScene();
            EnsureMapBoundaryBarriers();
        }
        AOTAudioSettings.Apply();
        SetupAmbience(false);
        SetMusicForMenu(false);
    }

    void SetupAmbience(bool enabledForScene)
    {
        if (ambienceSource != null)
        {
            Destroy(ambienceSource.gameObject);
            ambienceSource = null;
        }
        if (!enabledForScene) return;
        GameObject ambience = new GameObject("District Wind Ambience");
        ambience.transform.SetParent(transform, false);
        ambienceSource = ambience.AddComponent<AudioSource>();
        ambienceSource.clip = AOTAudioSynthesis.Get(AOTSoundEvent.DistrictWind);
        ambienceSource.loop = true;
        ambienceSource.spatialBlend = 0f;
        ambienceSource.volume = 0.1f * AOTAudioSettings.Effects;
        ambienceSource.Play();
    }

    static void EnsureMapBoundaryBarriers()
    {
        if (GameObject.Find("AOT_MapBoundaryBarriers") != null) return;

        Bounds mapBounds = new Bounds(Vector3.zero, new Vector3(520f, 10f, 520f));
        bool foundBounds = false;

        GameObject rootGround = GameObject.Find("root ground");
        if (rootGround != null)
        {
            Collider[] cols = rootGround.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < cols.Length; i++)
            {
                if (cols[i] == null) continue;
                if (!foundBounds) { mapBounds = cols[i].bounds; foundBounds = true; }
                else mapBounds.Encapsulate(cols[i].bounds);
            }
            if (!foundBounds)
            {
                Renderer[] rends = rootGround.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < rends.Length; i++)
                {
                    if (rends[i] == null) continue;
                    if (!foundBounds) { mapBounds = rends[i].bounds; foundBounds = true; }
                    else mapBounds.Encapsulate(rends[i].bounds);
                }
            }
        }

        if (!foundBounds)
            mapBounds = new Bounds(Vector3.zero, new Vector3(520f, 10f, 520f));

        int layer = LayerMask.NameToLayer("Ignore Raycast");
        if (layer < 0) layer = 2;

        const float thickness = 10f;
        const float height = 420f;
        const float inset = 1f;
        float centerY = mapBounds.max.y + 180f; // -30m below ground to +390m above
        float spanX = Mathf.Max(20f, mapBounds.size.x + thickness * 2f);
        float spanZ = Mathf.Max(20f, mapBounds.size.z + thickness * 2f);

        GameObject root = new GameObject("AOT_MapBoundaryBarriers");
        root.layer = layer;

        CreateBarrierWall(root.transform, "Barrier_North", layer,
            new Vector3(mapBounds.center.x, centerY, mapBounds.max.z - inset + thickness * 0.5f),
            new Vector3(spanX, height, thickness));
        CreateBarrierWall(root.transform, "Barrier_South", layer,
            new Vector3(mapBounds.center.x, centerY, mapBounds.min.z + inset - thickness * 0.5f),
            new Vector3(spanX, height, thickness));
        CreateBarrierWall(root.transform, "Barrier_East", layer,
            new Vector3(mapBounds.max.x - inset + thickness * 0.5f, centerY, mapBounds.center.z),
            new Vector3(thickness, height, spanZ));
        CreateBarrierWall(root.transform, "Barrier_West", layer,
            new Vector3(mapBounds.min.x + inset - thickness * 0.5f, centerY, mapBounds.center.z),
            new Vector3(thickness, height, spanZ));
    }

    static void CreateBarrierWall(Transform parent, string wallName, int layer, Vector3 worldPos, Vector3 size)
    {
        GameObject wall = new GameObject(wallName);
        wall.transform.SetParent(parent, false);
        wall.transform.position = worldPos;
        wall.layer = layer;
        BoxCollider col = wall.AddComponent<BoxCollider>();
        col.isTrigger = false;
        col.size = size;
    }

    void SetupMusic()
    {
        gameplayMusic = Resources.Load<AudioClip>("AOTMusic");
        menuOpeningMusic = Resources.Load<AudioClip>("AOTOpeningMusic");
        if (gameplayMusic == null && menuOpeningMusic == null) return;
        GameObject sourceObject = new GameObject("AOT Music Channel");
        sourceObject.transform.SetParent(transform, false);
        musicSource = sourceObject.AddComponent<AudioSource>();
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        musicSource.volume = AOTAudioSettings.Music;
        SetMusicForMenu(!AOTProgression.MissionActive);
    }

    void SetMusicForMenu(bool showMenu)
    {
        if (musicSource == null) return;
        if (!showMenu)
        {
            musicSource.Stop();
            musicSource.clip = null;
            return;
        }

        AudioClip target = menuOpeningMusic != null ? menuOpeningMusic : gameplayMusic;
        if (target == null) return;
        if (musicSource.clip == target && musicSource.isPlaying) return;

        musicSource.Stop();
        musicSource.clip = target;
        musicSource.loop = true;
        musicSource.volume = AOTAudioSettings.Music;
        musicSource.time = 0f;
        musicSource.Play();
    }

    const float MinTitanSpawnSpacing = 22f;

    void ConfigureTitans(string sceneName)
    {
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost) return;
        TitanHealth[] placed = FindObjectsByType<TitanHealth>();
        int targetCount = AOTProgression.MissionTitanTarget;
        var usedSpawns = new List<Vector3>(targetCount);
        int active = 0;
        // Collect all 7 normal AoTWA Titan variant prefabs (excluding Cart Titan, which spawns separately as Abnormal).
        GameObject[] loadedVariants = Resources.LoadAll<GameObject>("TitanVariants");
        List<GameObject> normalPrefabs = new List<GameObject>();
        GameObject cartPrefab = null;
        if (loadedVariants != null)
        {
            for (int v = 0; v < loadedVariants.Length; v++)
            {
                GameObject candidate = loadedVariants[v];
                if (candidate == null) continue;
                if (candidate.name == "AoTWA_Cart")
                    cartPrefab = candidate;
                else if (candidate.GetComponent<TitanHealth>() != null && candidate.GetComponent<TitanAI>() != null)
                {
                    Animator candAnim = candidate.GetComponentInChildren<Animator>(true);
                    bool animValid = candAnim != null && candAnim.isHuman && candAnim.avatar != null && candAnim.avatar.isValid;
                    if (animValid)
                        normalPrefabs.Add(candidate);
                    else
                        Debug.LogWarning("[AOT Titan Spawn] Humanoid avatar geçersiz olduğu için atlandı: " + candidate.name);
                }
            }
        }
        GameObject fallbackPrefab = Resources.Load<GameObject>("AOTBasicTitan");

        // Disable pre-placed legacy Titan1 scene instances when AoTWA variants are ready so only the new models appear.
        bool useAoTwaVariants = normalPrefabs.Count > 0;
        if (useAoTwaVariants)
        {
            for (int i = 0; i < placed.Length; i++)
            {
                if (placed[i] != null)
                    placed[i].gameObject.SetActive(false);
            }
        }
        else
        {
            for (int i = 0; i < placed.Length; i++)
            {
                TitanHealth titan = placed[i];
                if (titan == null) continue;
                if (active >= targetCount) { titan.gameObject.SetActive(false); continue; }

                Vector3 position = GetTitanSpawnPoint(active, targetCount, usedSpawns);
                usedSpawns.Add(position);
                CharacterController cc = titan.GetComponent<CharacterController>();
                bool ccWasEnabled = cc != null && cc.enabled;
                if (ccWasEnabled) cc.enabled = false;
                titan.transform.SetPositionAndRotation(
                    position,
                    Quaternion.LookRotation(new Vector3(-position.x, 0f, -position.z).normalized) * Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f));
                if (ccWasEnabled) cc.enabled = true;

                active++;
                titan.ConfigureForMission(AOTProgression.GetTitanHealth(AOTProgression.SelectedMission));
                if (AOTMultiplayer.IsConnected)
                {
                    Unity.Netcode.NetworkObject networkObject = titan.GetComponent<Unity.Netcode.NetworkObject>();
                    if (networkObject != null && !networkObject.IsSpawned) networkObject.Spawn();
                }
                TitanAI ai = titan.GetComponent<TitanAI>();
                if (ai != null)
                {
                    ai.moveSpeed = AOTProgression.GetTitanMoveSpeed(AOTProgression.SelectedMission);
                    ai.turnSpeed = Mathf.Min(ai.turnSpeed, 30f);
                }
            }
        }

        if (active >= targetCount) { AOTOptionalObjectives.SyncTotalTitansOnMap(active); return; }
        if (!useAoTwaVariants && fallbackPrefab == null) { AOTOptionalObjectives.SyncTotalTitansOnMap(active); return; }

        // Spawn mission-scaled Abnormal Cart Titans (replaces normal titans without increasing total count).
        int cartQuota = 0;
        if (cartPrefab != null && cartPrefab.GetComponent<TitanHealth>() != null && cartPrefab.GetComponent<TitanAI>() != null)
        {
            switch (AOTProgression.SelectedMission)
            {
                case AOTMissionRank.Easy:
                    cartQuota = 0;
                    break;
                case AOTMissionRank.Normal:
                    cartQuota = Random.Range(1, 4); // 1-3
                    break;
                case AOTMissionRank.Hard:
                    cartQuota = Random.Range(2, 4); // 2-3
                    break;
                case AOTMissionRank.Severe:
                    cartQuota = Random.Range(2, 5); // 2-4
                    break;
                case AOTMissionRank.Aberrant:
                    cartQuota = Random.Range(3, 6); // 3-5
                    break;
            }
            cartQuota = Mathf.Min(cartQuota, Mathf.Max(0, targetCount - active));
        }

        for (int i = active; i < targetCount; i++)
        {
            bool spawnCart = i < active + cartQuota;
            GameObject prefabToSpawn = spawnCart
                ? cartPrefab
                : (useAoTwaVariants ? normalPrefabs[Random.Range(0, normalPrefabs.Count)] : fallbackPrefab);
            if (prefabToSpawn == null) continue;

            Vector3 position = GetTitanSpawnPoint(i, targetCount, usedSpawns);
            usedSpawns.Add(position);
            Quaternion rotation = Quaternion.LookRotation(new Vector3(-position.x, 0f, -position.z).normalized)
                * Quaternion.Euler(0f, Random.Range(-35f, 35f), 0f);
            GameObject spawned = Instantiate(prefabToSpawn, position, rotation);
            spawned.name = spawnCart ? ("Abnormal Cart Titan " + (i - active + 1)) : ("Mission Titan " + (i + 1));

            TitanHealth health = spawned.GetComponent<TitanHealth>();
            if (health != null) health.ConfigureForMission(AOTProgression.GetTitanHealth(AOTProgression.SelectedMission));

            TitanAI ai = spawned.GetComponent<TitanAI>();
            if (ai != null)
            {
                ai.moveSpeed = spawnCart
                    ? AOTProgression.GetTitanMoveSpeed(AOTProgression.SelectedMission) * 1.2f
                    : AOTProgression.GetTitanMoveSpeed(AOTProgression.SelectedMission);
                ai.turnSpeed = Mathf.Min(ai.turnSpeed, spawnCart ? 42f : 30f);
                if (spawnCart) ai.isCartTitan = true;
            }
            if (AOTMultiplayer.IsConnected)
            {
                Unity.Netcode.NetworkObject networkObject = spawned.GetComponent<Unity.Netcode.NetworkObject>();
                if (networkObject != null) networkObject.Spawn();
            }
        }
        AOTOptionalObjectives.SyncTotalTitansOnMap(targetCount);
    }

    static bool IsClearOfOtherTitans(Vector3 candidate, List<Vector3> usedSpawns, float minSpacing)
    {
        float minSqr = minSpacing * minSpacing;
        for (int i = 0; i < usedSpawns.Count; i++)
        {
            Vector3 diff = candidate - usedSpawns[i];
            diff.y = 0f;
            if (diff.sqrMagnitude < minSqr)
                return false;
        }
        return true;
    }

    Vector3 GetTitanSpawnPoint(int index, int count, List<Vector3> usedSpawns)
    {
        // Guarantee Titans on the East side across the river (x > 143 inside the district wall).
        int eastSideQuota = count >= 6 ? 2 : (count >= 2 ? 1 : 0);
        if (index < eastSideQuota)
        {
            float[] eastSpacings = { MinTitanSpawnSpacing, 12f, 6f };
            for (int tier = 0; tier < eastSpacings.Length; tier++)
            {
                float minSpacing = eastSpacings[tier];
                for (int attempt = 0; attempt < 64; attempt++)
                {
                    Vector3 candidate = new Vector3(Random.Range(146f, 196f), 0f, Random.Range(-125f, 125f));
                    if (TryGetTitanSpawnGround(candidate, out Vector3 grounded) &&
                        IsClearOfOtherTitans(grounded, usedSpawns, minSpacing))
                    {
                        return grounded;
                    }
                }
            }
        }

        // Guarantee at least 1 Titan in every region/sector of Shiganshina.
        const int sectorCount = 6;
        if (index < sectorCount)
        {
            float sectorSpan = (Mathf.PI * 2f) / sectorCount;
            float sectorStart = index * sectorSpan;
            float[] sectorRadii = { 110f, 175f };
            float[] sectorSpacings = { MinTitanSpawnSpacing, 12f };
            for (int tier = 0; tier < sectorSpacings.Length; tier++)
            {
                float minSpacing = sectorSpacings[tier];
                for (int attempt = 0; attempt < 48; attempt++)
                {
                    float angle = sectorStart + Random.Range(0.05f, 0.95f) * sectorSpan;
                    float radius = Random.Range(68f, Mathf.Min(215f, sectorRadii[tier] + 45f));
                    Vector3 candidate = new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
                    if (TryGetTitanSpawnGround(candidate, out Vector3 grounded) &&
                        IsClearOfOtherTitans(grounded, usedSpawns, minSpacing))
                    {
                        return grounded;
                    }
                }
            }
        }

        float[] spacingTiers = { MinTitanSpawnSpacing, 14f, 8f };
        for (int tier = 0; tier < spacingTiers.Length; tier++)
        {
            float minSpacing = spacingTiers[tier];
            int attempts = tier == 0 ? 64 : 40;
            for (int attempt = 0; attempt < attempts; attempt++)
            {
                float angle = Random.Range(0f, Mathf.PI * 2f);
                float radius = Random.Range(72f, 220f);
                Vector3 candidate = new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
                if (TryGetTitanSpawnGround(candidate, out Vector3 grounded) &&
                    IsClearOfOtherTitans(grounded, usedSpawns, minSpacing))
                {
                    return grounded;
                }
            }
        }

        // Outer ring scan with spacing check before final safe fallback.
        float startAngle = Random.Range(0f, Mathf.PI * 2f);
        for (int attempt = 0; attempt < 72; attempt++)
        {
            float angle = startAngle + attempt * (Mathf.PI * 2f / 72f);
            Vector3 candidate = new Vector3(Mathf.Sin(angle) * 220f, 0f, Mathf.Cos(angle) * 220f);
            if (TryGetTitanSpawnGround(candidate, out Vector3 grounded) &&
                IsClearOfOtherTitans(grounded, usedSpawns, 12f))
            {
                return grounded;
            }
        }

        return new Vector3(Mathf.Sin(startAngle) * 220f, 0.15f, Mathf.Cos(startAngle) * 220f);
    }

    static bool IsInsideEastCanalZone(Vector3 point)
    {
        return Mathf.Abs(point.x - 125f) <= 18f && point.z >= -202f && point.z <= 222f;
    }

    static bool IsInsideDistrictWall(Vector3 point)
    {
        // Keep spawns strictly inside Shiganshina's inner wall perimeter.
        float horizSqr = point.x * point.x + point.z * point.z;
        return horizSqr <= 200f * 200f && point.z <= 205f && point.z >= -205f;
    }

    static bool TryGetTitanSpawnGround(Vector3 candidate, out Vector3 grounded)
    {
        grounded = default;
        if (!IsInsideDistrictWall(candidate) || IsInsideEastCanalZone(candidate))
            return false;

        Vector3 rayOrigin = new Vector3(candidate.x, 180f, candidate.z);
        RaycastHit[] hits = Physics.RaycastAll(rayOrigin, Vector3.down, 260f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (hits.Length == 0) return false;
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        RaycastHit fallback = default;
        bool hasFallback = false;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null) continue;
            if (IsBlockedSpawnObstacle(hit.collider.transform)) return false;

            if (IsTitanSpawnGroundCollider(hit))
            {
                grounded = hit.point + Vector3.up * 0.35f;
                return IsInsideDistrictWall(grounded) && !IsInsideEastCanalZone(grounded) && IsSpawnClearOfObstacles(grounded);
            }

            if (!hasFallback && hit.normal.y >= 0.7f && hit.point.y <= 1.2f)
            {
                fallback = hit;
                hasFallback = true;
            }
        }

        if (!hasFallback) return false;
        grounded = fallback.point + Vector3.up * 0.35f;
        return IsInsideDistrictWall(grounded) && !IsInsideEastCanalZone(grounded) && IsSpawnClearOfObstacles(grounded);
    }

    static bool IsTitanSpawnGroundCollider(RaycastHit hit)
    {
        if (hit.collider is TerrainCollider) return true;
        string objectName = hit.collider.gameObject.name;
        // Never allow spawning on Surrounding Hills outside the district walls.
        if (objectName == "Surrounding Hills") return false;
        return hit.normal.y >= 0.7f &&
            hit.point.y <= 1.2f &&
            (objectName.IndexOf("Ground", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
             objectName.IndexOf("Terrain", System.StringComparison.OrdinalIgnoreCase) >= 0);
    }

    static readonly Collider[] spawnOverlapBuffer = new Collider[64];

    static bool IsSpawnClearOfObstacles(Vector3 point)
    {
        Vector3 center = point + Vector3.up * 2.8f;
        const float clearRadius = 5.5f;
        int hitCount = Physics.OverlapSphereNonAlloc(center, clearRadius, spawnOverlapBuffer,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        if (hitCount == spawnOverlapBuffer.Length)
        {
            Collider[] nearby = Physics.OverlapSphere(center, clearRadius,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < nearby.Length; i++)
                if (nearby[i] != null && IsBlockedSpawnObstacle(nearby[i].transform)) return false;
            return true;
        }
        for (int i = 0; i < hitCount; i++)
            if (spawnOverlapBuffer[i] != null && IsBlockedSpawnObstacle(spawnOverlapBuffer[i].transform)) return false;
        return true;
    }

    static bool IsBlockedSpawnObstacle(Transform candidate)
    {
        for (Transform current = candidate; current != null; current = current.parent)
        {
            string objectName = current.name;
            if (objectName.StartsWith("Shiganshina House ", System.StringComparison.Ordinal) ||
                objectName.StartsWith("Existing House Model | Outer Ward ", System.StringComparison.Ordinal) ||
                objectName.Equals("Shiganshina_Medieval_Houses", System.StringComparison.OrdinalIgnoreCase) ||
                objectName.IndexOf("House", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("WatchTower", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("Watch Tower", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("Commandery", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("HQ", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("Landmark", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("Canal", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("Savak", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("Wall", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                objectName.IndexOf("Gate", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return true;
            }
        }
        return false;
    }

    void Update()
    {
        UpdateDiscordPresence();
        if (menuScene)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (waitingForKey) CaptureRebind();
            return;
        }
        if (!sceneReady || !AOTProgression.MissionActive || resultShown) return;
        AOTProgression.TickMission(Time.deltaTime);
        if (player != null && player.isDead && (!AOTMultiplayer.IsConnected || AOTMultiplayer.AreAllConnectedPlayersDead()))
            FinishMission(false);
        else if (AOTProgression.MissionTitanKills >= AOTProgression.MissionTitanTarget)
            FinishMission(true);
    }

    void FinishMission(bool success, bool fromNetworkSync = false)
    {
        if (resultShown) return;
        resultShown = true;
        missionSuccess = success;
        if (!fromNetworkSync && AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost)
        {
            AOTNetworkPlayer hostPlayer = AOTMultiplayer.LocalPlayer != null
                ? AOTMultiplayer.LocalPlayer.GetComponent<AOTNetworkPlayer>()
                : null;
            if (hostPlayer != null)
                hostPlayer.BroadcastMissionResultsFromServer(success, AOTProgression.MissionElapsed,
                    AOTProgression.MissionTitanKills, AOTProgression.MissionTitanTarget);
        }
        AOTCloudProfileService.ReportMission(AOTProgression.MissionCloudReportId,
            AOTProgression.MissionPersonalTitanKills, AOTProgression.MissionOdmDamage,
            success, AOTProgression.MissionBestKillStreak);
        missionReward = AOTProgression.FinishMission(success);
        UpdateDiscordPresence();
        page = Page.Results;
        if (!AOTMultiplayer.IsConnected)
            Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    public static void ApplySyncedMissionResults(bool success)
    {
        if (instance == null || instance.resultShown) return;
        instance.FinishMission(success, true);
    }

    void OnGUI()
    {
        float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1600f, Screen.height / 900f), 0.55f, 1.25f);
        EnsureStyles(scale);
        if (menuScene)
        {
            DrawShell();
            DrawMenuPage(scale);
        }
        else if (resultShown)
        {
            DrawShell();
            DrawResults(scale);
        }
        else if (sceneReady && AOTProgression.MissionActive)
        {
            DrawCombatHUD(scale);
        }
    }

    void DrawShell()
    {
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), darkTexture);
        GUI.DrawTexture(new Rect(Screen.width * 0.07f, Screen.height * 0.07f,
            Screen.width * 0.86f, Screen.height * 0.86f), panelTexture);
        GUI.DrawTexture(new Rect(Screen.width * 0.07f, Screen.height * 0.07f,
            Screen.width * 0.86f, 3f), goldTexture);
        GUI.DrawTexture(new Rect(Screen.width * 0.07f, Screen.height * 0.93f,
            Screen.width * 0.86f, 2f), goldTexture);
    }

    void DrawMenuPage(float scale)
    {
        float left = Screen.width * 0.12f;
        float top = Screen.height * 0.11f;
        GUI.Label(new Rect(left, top, Screen.width * 0.5f, 64f * scale), "WALLS OF SHIGANSHINA", titleStyle);
        GUI.Label(new Rect(left, top + 58f * scale, Screen.width * 0.6f, 32f * scale),
            "SCOUT REGIMENT  /  DISTRICT COMMAND", mutedStyle);
        GUI.Label(new Rect(Screen.width * 0.65f, top + 8f * scale, Screen.width * 0.23f, 28f * scale),
            "LVL " + AOTSkillSystem.Level + "  •  GEAR " + AOTProgression.OverallGradeName + "  •  ◆ " + AOTProgression.Currency, headingStyle);
        float xpBarW = Screen.width * 0.22f;
        float xpBarH = 8f * scale;
        float xpBarX = Screen.width * 0.65f;
        float xpBarY = top + 38f * scale;
        GUI.color = new Color(0.08f, 0.1f, 0.12f, 0.9f);
        GUI.DrawTexture(new Rect(xpBarX, xpBarY, xpBarW, xpBarH), Texture2D.whiteTexture);
        GUI.color = new Color(0.85f, 0.68f, 0.32f, 0.95f);
        GUI.DrawTexture(new Rect(xpBarX, xpBarY, xpBarW * AOTSkillSystem.LevelProgress01, xpBarH), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(xpBarX, xpBarY + xpBarH + 2f * scale, xpBarW, 20f * scale),
            "XP " + AOTSkillSystem.CurrentXp + "/" + AOTSkillSystem.XpRequiredForNextLevel + "  •  SP: " + AOTSkillSystem.SkillPoints, mutedStyle);

        switch (page)
        {
            case Page.Main: DrawMainMenu(scale); break;
            case Page.Missions: DrawMissions(scale); break;
            case Page.Party: AOTMultiplayer.DrawPartyMenu(scale); break;
            case Page.Equipment: DrawEquipment(scale); break;
            case Page.SkillTree: DrawSkillTree(scale); break;
            case Page.Family: DrawFamilyPage(scale); break;
            case Page.Market: DrawMarket(scale); break;
            case Page.Inventory: DrawInventory(scale); break;
            case Page.Settings: DrawSettings(scale); break;
            case Page.Stats: DrawStats(scale); break;
            case Page.Profile: DrawProfile(scale); break;
            case Page.Leaderboards: DrawLeaderboards(scale); break;
        }

        string notice = AOTMultiplayer.DisconnectNotice;
        if (!string.IsNullOrEmpty(notice))
        {
            float nw = Mathf.Clamp(560f * scale, 360f, Screen.width * 0.82f);
            float nh = 54f * scale;
            float btnW = 112f * scale;
            float nx = (Screen.width - nw) * 0.5f;
            float ny = Screen.height - nh - 26f * scale;
            GUI.color = new Color(0.88f, 0.34f, 0.28f, 0.85f);
            GUI.DrawTexture(new Rect(nx - 1f, ny - 1f, nw + 2f, nh + 2f), Texture2D.whiteTexture);
            GUI.color = new Color(0.08f, 0.05f, 0.05f, 0.94f);
            GUI.DrawTexture(new Rect(nx, ny, nw, nh), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(nx + 16f * scale, ny + 6f * scale, nw - btnW - 40f * scale, nh - 12f * scale), notice, bodyStyle);
            GUIStyle okStyle = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.Max(12, Mathf.RoundToInt(14f * scale)),
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(8, 8, 2, 2)
            };
            if (GUI.Button(new Rect(nx + nw - btnW - 14f * scale, ny + 9f * scale, btnW, nh - 18f * scale), "TAMAM", okStyle))
                AOTMultiplayer.ClearDisconnectNotice();
        }
    }

    void DrawMainMenu(float scale)
    {
        bool prevEnabled = GUI.enabled;
        if (showQuitConfirm) GUI.enabled = false;

        float x = Screen.width * 0.5f - 175f * scale;
        float y = Screen.height * 0.34f;
        GUI.Label(new Rect(x, y - 45f * scale, 350f * scale, 32f * scale), "SHIGANSHINA DISTRICT", headingStyle);
        if (MenuButton("PLAY  /  MISSIONS", new Rect(x, y, 350f * scale, 54f * scale), true, scale)) page = Page.Missions;
        if (MenuButton("EQUIPMENT DEVELOPMENT", new Rect(x, y + 64f * scale, 350f * scale, 48f * scale), false, scale)) page = Page.Equipment;
        string skillLabel = AOTSkillSystem.SkillPoints > 0
            ? "SKILL TREE  (" + AOTSkillSystem.SkillPoints + " SP)"
            : "SKILL TREE";
        if (MenuButton(skillLabel, new Rect(x, y + 120f * scale, 350f * scale, 48f * scale), AOTSkillSystem.SkillPoints > 0, scale))
        {
            showSlotPicker = false;
            showResetConfirm = false;
            page = Page.SkillTree;
        }
        string familyLabel = AOTFamilySystem.AvailableSpins > 0
            ? "FAMILY  (" + AOTFamilySystem.AvailableSpins + " SPIN)"
            : "FAMILY";
        if (MenuButton(familyLabel, new Rect(x, y + 176f * scale, 350f * scale, 46f * scale), AOTFamilySystem.AvailableSpins > 0, scale))
            page = Page.Family;
        if (MenuButton("MARKET", new Rect(x, y + 230f * scale, 168f * scale, 46f * scale), false, scale)) page = Page.Market;
        if (MenuButton("INVENTORY", new Rect(x + 182f * scale, y + 230f * scale, 168f * scale, 46f * scale), false, scale)) page = Page.Inventory;
        if (MenuButton("STATS", new Rect(x, y + 284f * scale, 168f * scale, 46f * scale), false, scale)) page = Page.Stats;
        if (MenuButton("PROFILE", new Rect(x + 182f * scale, y + 284f * scale, 168f * scale, 46f * scale), false, scale)) page = Page.Profile;
        if (MenuButton("SETTINGS", new Rect(x, y + 338f * scale, 350f * scale, 46f * scale), false, scale)) page = Page.Settings;
        if (MenuButton("FRIEND PARTY  /  CO-OP", new Rect(x, y + 392f * scale, 350f * scale, 46f * scale), false, scale)) page = Page.Party;
        if (MenuButton("OYUNDAN ÇIK", new Rect(x, y + 446f * scale, 350f * scale, 46f * scale), false, scale)) showQuitConfirm = true;
        GUI.Label(new Rect(x - 100f * scale, y + 502f * scale, 550f * scale, 28f * scale), "One district. One purpose. Humanity moves forward.", mutedStyle);
        DrawOnlineProfile(scale);

        GUI.enabled = prevEnabled;
        if (showQuitConfirm) DrawQuitConfirmDialog(scale);
    }

    void DrawQuitConfirmDialog(float scale)
    {
        Color prevColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.72f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prevColor;

        float w = 440f * scale;
        float h = 190f * scale;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;
        DrawCard(new Rect(x, y, w, h));

        GUI.Label(new Rect(x + 24f * scale, y + 32f * scale, w - 48f * scale, 56f * scale),
            "Oyundan çıkmak istediğine emin misin?", headingStyle);

        float btnW = 160f * scale;
        float btnH = 46f * scale;
        float btnY = y + h - btnH - 28f * scale;
        float gap = 24f * scale;
        float startX = x + (w - (btnW * 2f + gap)) * 0.5f;

        if (MenuButton("EVET", new Rect(startX, btnY, btnW, btnH), true, scale))
        {
            showQuitConfirm = false;
            QuitGame();
        }
        if (MenuButton("HAYIR", new Rect(startX + btnW + gap, btnY, btnW, btnH), false, scale))
        {
            showQuitConfirm = false;
        }
    }

    void QuitGame()
    {
        PlayerPrefs.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void DrawOnlineProfile(float scale)
    {
        AOTCloudProfileService online = AOTCloudProfileService.Instance;
        float x = Screen.width * 0.65f;
        float y = Screen.height * 0.31f;
        float width = Screen.width * 0.27f;
        float height = 205f * scale;
        DrawCard(new Rect(x, y, width, height));
        GUI.Label(new Rect(x + 18f * scale, y + 12f * scale, width - 36f * scale, 30f * scale),
            "ONLINE SCOUT PROFILE", headingStyle);

        if (online == null || !online.IsConfigured)
        {
            GUI.Label(new Rect(x + 18f * scale, y + 49f * scale, width - 36f * scale, 65f * scale),
                "Cloud profile is not configured. You can still play missions offline.", mutedStyle);
            if (MenuButton("ONLINE LEADERBOARDS", new Rect(x + 18f * scale, y + 130f * scale, width - 36f * scale, 34f * scale), true, scale))
                page = Page.Leaderboards;
            GUI.Label(new Rect(x + 18f * scale, y + 169f * scale, width - 36f * scale, 28f * scale),
                "No local-only leaderboard is shown.", mutedStyle);
        }
        else if (!online.IsReady)
        {
            GUI.Label(new Rect(x + 18f * scale, y + 49f * scale, width - 36f * scale, 70f * scale),
                online.Status, mutedStyle);
            if (MenuButton("ONLINE LEADERBOARDS", new Rect(x + 18f * scale, y + 130f * scale, width - 36f * scale, 34f * scale), true, scale))
            {
                page = Page.Leaderboards;
                _ = online.RefreshLeaderboardsAsync();
            }
        }
        else if (editingNickname)
        {
            GUI.Label(new Rect(x + 18f * scale, y + 48f * scale, width - 36f * scale, 28f * scale),
                online.NeedsNickname ? "Choose your unique nickname" : "Change nickname (old names stay reserved)", bodyStyle);
            nicknameDraft = GUI.TextField(new Rect(x + 18f * scale, y + 83f * scale, width - 36f * scale, 34f * scale),
                nicknameDraft ?? string.Empty, 16);
            float halfBtnW = (width - 44f * scale) * 0.5f;
            if (MenuButton(online.IsBusy ? "SAVING…" : "SAVE NICKNAME",
                new Rect(x + 18f * scale, y + 126f * scale, halfBtnW, 34f * scale), true, scale,
                !online.IsBusy))
                SaveNicknameAsync(online);
            if (MenuButton("CANCEL",
                new Rect(x + 26f * scale + halfBtnW, y + 126f * scale, halfBtnW, 34f * scale), false, scale,
                !online.IsBusy))
                editingNickname = false;
            GUI.Label(new Rect(x + 18f * scale, y + 165f * scale, width - 36f * scale, 32f * scale),
                online.Status, mutedStyle);
        }
        else
        {
            string displayName = string.IsNullOrEmpty(online.Nickname) ? "—" : online.Nickname;
            GUI.Label(new Rect(x + 18f * scale, y + 50f * scale, width - 36f * scale, 30f * scale),
                "SCOUT  /  " + displayName, bodyStyle);
            if (MenuButton("CHANGE NICKNAME", new Rect(x + 18f * scale, y + 86f * scale, width - 36f * scale, 34f * scale), false, scale))
            {
                editingNickname = true;
                nicknameDraft = online.Nickname ?? string.Empty;
            }
            if (MenuButton("ONLINE LEADERBOARDS", new Rect(x + 18f * scale, y + 130f * scale, width - 36f * scale, 34f * scale), true, scale))
            {
                page = Page.Leaderboards;
                _ = online.RefreshLeaderboardsAsync();
            }
            GUI.Label(new Rect(x + 18f * scale, y + 169f * scale, width - 36f * scale, 28f * scale), online.Status, mutedStyle);
        }
    }

    async void SaveNicknameAsync(AOTCloudProfileService online)
    {
        if (online == null) return;
        bool saved = await online.SaveNicknameAsync(nicknameDraft);
        if (saved) editingNickname = false;
    }

    void DrawLeaderboards(float scale)
    {
        float x = Screen.width * 0.12f;
        float y = Screen.height * 0.24f;
        GUI.Label(new Rect(x, y - 45f * scale, 650f * scale, 36f * scale), "ONLINE SCOUT LEADERBOARDS", headingStyle);
        AOTCloudProfileService online = AOTCloudProfileService.Instance;
        if (MenuButton(online != null && online.IsBusy ? "LOADING…" : "REFRESH",
            new Rect(Screen.width * 0.76f, y - 48f * scale, 160f * scale, 38f * scale), false, scale,
            online != null && online.IsReady && !online.IsBusy))
            _ = online.RefreshLeaderboardsAsync();

        if (online == null || !online.IsConfigured || !online.IsReady)
        {
            DrawCard(new Rect(x, y, Screen.width * 0.76f, Screen.height * 0.45f));
            GUI.Label(new Rect(x + 24f * scale, y + 24f * scale, Screen.width * 0.72f, 60f * scale),
                online != null ? online.Status : "Online profile is not configured.", bodyStyle);
        }
        else
        {
            string[] headings = { "MOST TITAN KILLS", "MOST ODM DAMAGE", "MOST MISSIONS", "BEST KILL STREAK" };
            float gap = 12f * scale;
            float cardWidth = (Screen.width * 0.76f - gap * 3f) / 4f;
            for (int column = 0; column < 4; column++)
            {
                float cardX = x + column * (cardWidth + gap);
                DrawCard(new Rect(cardX, y, cardWidth, Screen.height * 0.48f));
                GUI.Label(new Rect(cardX + 12f * scale, y + 14f * scale, cardWidth - 24f * scale, 52f * scale), headings[column], headingStyle);
                IReadOnlyList<AOTCloudProfileService.LeaderboardEntry> entries = online.GetLeaderboard(column);
                for (int row = 0; row < entries.Count && row < 10; row++)
                {
                    AOTCloudProfileService.LeaderboardEntry entry = entries[row];
                    float rowY = y + (71f + row * 32f) * scale;
                    GUI.Label(new Rect(cardX + 12f * scale, rowY, cardWidth - 82f * scale, 27f * scale),
                        (row + 1) + ".  " + entry.nickname, bodyStyle);
                    GUI.Label(new Rect(cardX + cardWidth - 76f * scale, rowY, 66f * scale, 27f * scale),
                        entry.score.ToString(), headingStyle);
                }
                if (entries.Count == 0)
                    GUI.Label(new Rect(cardX + 12f * scale, y + 75f * scale, cardWidth - 24f * scale, 40f * scale),
                        online.IsBusy ? "Loading…" : "No online scores yet.", mutedStyle);
            }
        }
        if (online != null && online.IsConfigured)
            GUI.Label(new Rect(x, Screen.height * 0.76f, Screen.width * 0.75f, 30f * scale), online.Status, mutedStyle);
        if (MenuButton("BACK", new Rect(x, Screen.height * 0.82f, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
    }

    void StartCrateOpenAnimation(AOTCrateType crateType)
    {
        if (!AOTCosmetics.TryOpenOwnedCrate(crateType, out AOTCosmeticItem rolled, out bool wasDup, out int refund))
        {
            marketFeedback = "Açılacak kasa yok.";
            marketFeedbackUntil = Time.unscaledTime + 3f;
            return;
        }

        activeCrateAnimType = crateType;
        marketLastItem = rolled;
        marketLastWasDuplicate = wasDup;
        marketLastRefund = refund;
        selectedInventoryIsCrate = false;
        selectedInventoryItemId = rolled.id;

        List<AOTCosmeticItem> pool = AOTCosmetics.GetCratePool(crateType);
        crateStrip.Clear();
        for (int i = 0; i < CrateStripCount; i++)
        {
            if (i == CrateWinnerIndex)
                crateStrip.Add(rolled);
            else if (pool.Count > 0)
                crateStrip.Add(pool[Random.Range(0, pool.Count)]);
            else
                crateStrip.Add(rolled);
        }

        showCrateBuyPrompt = false;
        crateAnimating = true;
        crateResultVisible = false;
        crateAnimStartTime = Time.unscaledTime;
    }

    void DrawCrateBuyPromptDialog(float scale)
    {
        AOTCrateDefinition crate = AOTCosmetics.GetCrate(pendingOpenCrateType);
        Color prevColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.72f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prevColor;

        float w = 480f * scale;
        float h = 210f * scale;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;
        DrawCard(new Rect(x, y, w, h));

        GUI.color = crate.accentColor;
        GUI.DrawTexture(new Rect(x, y, w, 4f * scale), Texture2D.whiteTexture);
        GUI.color = prevColor;

        GUI.Label(new Rect(x + 24f * scale, y + 26f * scale, w - 48f * scale, 34f * scale),
            "KASA ENVANTERE EKLENDİ", headingStyle);
        GUI.Label(new Rect(x + 24f * scale, y + 66f * scale, w - 48f * scale, 50f * scale),
            crate.displayName + " satın alındı. Şimdi açmak ister misin?", bodyStyle);

        float btnW = 190f * scale;
        float btnH = 46f * scale;
        float btnY = y + h - btnH - 26f * scale;
        float gap = 24f * scale;
        float startX = x + (w - (btnW * 2f + gap)) * 0.5f;

        if (MenuButton("ŞİMDİ AÇ", new Rect(startX, btnY, btnW, btnH), true, scale))
        {
            StartCrateOpenAnimation(pendingOpenCrateType);
        }
        if (MenuButton("SONRA AÇ", new Rect(startX + btnW + gap, btnY, btnW, btnH), false, scale))
        {
            showCrateBuyPrompt = false;
            marketFeedback = crate.displayName + " envantere eklendi.";
            marketFeedbackUntil = Time.unscaledTime + 4f;
        }
    }

    void DrawCrateAnimationOverlay(float scale)
    {
        Color prevColor = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.80f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prevColor;

        float elapsed = Time.unscaledTime - crateAnimStartTime;
        float t = Mathf.Clamp01(elapsed / CrateAnimDuration);
        if (crateAnimating && t >= 1f)
        {
            crateAnimating = false;
            crateResultVisible = true;
        }

        float eased = 1f - Mathf.Pow(1f - t, 3f);
        AOTCrateDefinition crate = AOTCosmetics.GetCrate(activeCrateAnimType);

        float panelW = Mathf.Min(Screen.width * 0.82f, 860f * scale);
        float panelH = crateResultVisible ? 380f * scale : 240f * scale;
        float px = (Screen.width - panelW) * 0.5f;
        float py = (Screen.height - panelH) * 0.5f;
        DrawCard(new Rect(px, py, panelW, panelH));

        GUI.Label(new Rect(px + 24f * scale, py + 18f * scale, panelW - 48f * scale, 34f * scale),
            crate.displayName + (crateAnimating ? "  /  AÇILIYOR..." : "  /  AÇILDI!"), headingStyle);

        // Roulette strip
        float stripX = px + 24f * scale;
        float stripY = py + 62f * scale;
        float stripW = panelW - 48f * scale;
        float stripH = 128f * scale;
        GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.96f);
        GUI.DrawTexture(new Rect(stripX, stripY, stripW, stripH), Texture2D.whiteTexture);
        GUI.color = prevColor;

        float cardW = 120f * scale;
        float cardH = 104f * scale;
        float cardGap = 10f * scale;
        float stride = cardW + cardGap;
        float startOffset = 2f * stride;
        float targetOffset = CrateWinnerIndex * stride;
        float currentOffset = Mathf.Lerp(startOffset, targetOffset, eased);
        float centerX = stripW * 0.5f;

        GUI.BeginGroup(new Rect(stripX, stripY, stripW, stripH));
        for (int i = 0; i < crateStrip.Count; i++)
        {
            AOTCosmeticItem item = crateStrip[i];
            if (item == null) continue;
            float cx = centerX - currentOffset + i * stride - cardW * 0.5f;
            if (cx + cardW < -10f || cx > stripW + 10f) continue;

            float cy = (stripH - cardH) * 0.5f;
            Color rarityCol = AOTCosmetics.GetRarityColor(item.rarity);
            DrawCosmeticSwatch(new Rect(cx, cy, cardW, cardH), item, rarityCol);

            GUI.color = new Color(0f, 0f, 0f, 0.72f);
            GUI.DrawTexture(new Rect(cx + 3f, cy + cardH - 22f * scale, cardW - 6f, 19f * scale), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUIStyle lbl = new GUIStyle(bodyStyle)
            {
                fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * scale)),
                alignment = TextAnchor.MiddleCenter
            };
            GUI.Label(new Rect(cx + 4f, cy + cardH - 22f * scale, cardW - 8f, 19f * scale), item.displayName, lbl);
        }
        GUI.EndGroup();

        // Center gold selector needle
        GUI.color = new Color(1f, 0.86f, 0.30f, 1f);
        GUI.DrawTexture(new Rect(stripX + stripW * 0.5f - 2f, stripY - 4f, 4f, stripH + 8f), Texture2D.whiteTexture);
        GUI.color = prevColor;

        if (crateResultVisible && marketLastItem != null)
        {
            Color rarityCol = AOTCosmetics.GetRarityColor(marketLastItem.rarity);
            float resY = stripY + stripH + 20f * scale;
            float sw = 96f * scale;
            DrawCosmeticSwatch(new Rect(px + 28f * scale, resY, sw, sw), marketLastItem, rarityCol);

            GUI.Label(new Rect(px + 144f * scale, resY + 4f * scale, panelW - 360f * scale, 34f * scale),
                marketLastItem.displayName, headingStyle);
            GUI.color = rarityCol;
            GUI.Label(new Rect(px + 144f * scale, resY + 38f * scale, panelW - 360f * scale, 26f * scale),
                AOTCosmetics.GetRarityName(marketLastItem.rarity) + "  •  " +
                AOTCosmetics.GetCategoryName(marketLastItem.category) +
                (marketLastWasDuplicate ? "  •  ZATEN VAR (+" + marketLastRefund + " CR)" : "  •  YENİ!"), bodyStyle);
            GUI.color = prevColor;
            GUI.Label(new Rect(px + 144f * scale, resY + 66f * scale, panelW - 360f * scale, 36f * scale),
                marketLastItem.description, mutedStyle);

            bool eq = AOTCosmetics.IsEquipped(marketLastItem.id);
            if (MenuButton(eq ? "KUŞANILDI" : "KUŞAN",
                new Rect(px + panelW - 200f * scale, resY + 2f * scale, 172f * scale, 42f * scale), !eq, scale, !eq))
            {
                AOTCosmetics.Equip(marketLastItem.id);
            }
            if (MenuButton("TAMAM",
                new Rect(px + panelW - 200f * scale, resY + 52f * scale, 172f * scale, 42f * scale), false, scale))
            {
                crateResultVisible = false;
            }
        }
    }

    void DrawMarket(float scale)
    {
        bool prevEnabled = GUI.enabled;
        if (showCrateBuyPrompt || showCrateContents || crateAnimating || crateResultVisible) GUI.enabled = false;

        float x = Screen.width * 0.13f;
        float y = Screen.height * 0.27f;
        float totalW = Screen.width * 0.74f;
        float gap = 24f * scale;
        float cardW = (totalW - gap) * 0.5f;
        float cardH = 264f * scale;

        GUI.Label(new Rect(x, y - 42f * scale, 500f * scale, 36f * scale), "MARKET  /  KASALAR", headingStyle);

        for (int i = 0; i < AOTCosmetics.AllCrates.Length; i++)
        {
            AOTCrateDefinition crate = AOTCosmetics.AllCrates[i];
            float cx = x + i * (cardW + gap);
            DrawCard(new Rect(cx, y, cardW, cardH));

            Color prevColor = GUI.color;
            GUI.color = crate.accentColor;
            GUI.DrawTexture(new Rect(cx, y, cardW, 4f * scale), Texture2D.whiteTexture);
            GUI.color = prevColor;

            int ownedCount = AOTCosmetics.GetCrateCount(crate.type);
            GUI.Label(new Rect(cx + 22f * scale, y + 18f * scale, cardW - 44f * scale, 36f * scale),
                crate.displayName + (ownedCount > 0 ? "  (x" + ownedCount + ")" : ""), headingStyle);
            GUI.Label(new Rect(cx + 22f * scale, y + 58f * scale, cardW - 44f * scale, 44f * scale),
                crate.description, bodyStyle);
            GUI.Label(new Rect(cx + 22f * scale, y + 108f * scale, cardW - 44f * scale, 30f * scale),
                "Olasılıklar:  Nadir %60  •  Epik %28  •  Efsanevi %12", mutedStyle);
            GUI.Label(new Rect(cx + 22f * scale, y + 144f * scale, cardW - 44f * scale, 32f * scale),
                "FİYAT  /  ◆ " + crate.price + " CR", headingStyle);

            bool canAfford = AOTProgression.Currency >= crate.price;
            float btnAreaW = cardW - 44f * scale;
            float infoBtnW = 128f * scale;
            float buyBtnW = btnAreaW - infoBtnW - 12f * scale;
            if (MenuButton(canAfford ? "SATIN AL  (" + crate.price + " CR)" : "YETERSİZ KREDİ",
                new Rect(cx + 22f * scale, y + 190f * scale, buyBtnW, 48f * scale), canAfford, scale, canAfford))
            {
                if (AOTCosmetics.TryBuyCrate(crate.type))
                {
                    pendingOpenCrateType = crate.type;
                    showCrateBuyPrompt = true;
                }
                else
                {
                    marketFeedback = "Yetersiz kredi.";
                    marketFeedbackUntil = Time.unscaledTime + 3f;
                }
            }
            if (MenuButton("İÇERİK",
                new Rect(cx + 22f * scale + buyBtnW + 12f * scale, y + 190f * scale, infoBtnW, 48f * scale), false, scale))
            {
                inspectCrateType = crate.type;
                showCrateContents = true;
            }
        }

        float ry = y + cardH + 22f * scale;
        if (Time.unscaledTime < marketFeedbackUntil && !string.IsNullOrEmpty(marketFeedback))
            GUI.Label(new Rect(x, ry, totalW, 34f * scale), marketFeedback, headingStyle);

        if (MenuButton("BACK", new Rect(x, Screen.height * 0.82f, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
        if (MenuButton("INVENTORY" + (AOTCosmetics.GetTotalCrateCount() > 0 ? "  (" + AOTCosmetics.GetTotalCrateCount() + ")" : ""),
            new Rect(x + 186f * scale, Screen.height * 0.82f, 220f * scale, 44f * scale), false, scale)) page = Page.Inventory;

        GUI.enabled = prevEnabled;
        if (showCrateContents) DrawCrateContentsDialog(scale);
        else if (showCrateBuyPrompt) DrawCrateBuyPromptDialog(scale);
        else if (crateAnimating || crateResultVisible) DrawCrateAnimationOverlay(scale);
    }

    void DrawCrateContentsDialog(float scale)
    {
        AOTCrateDefinition crate = AOTCosmetics.GetCrate(inspectCrateType);
        List<AOTCosmeticItem> pool = AOTCosmetics.GetCratePool(inspectCrateType);

        Color prev = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.78f);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prev;

        float w = Mathf.Min(Screen.width * 0.80f, 780f * scale);
        float h = 390f * scale;
        float x = (Screen.width - w) * 0.5f;
        float y = (Screen.height - h) * 0.5f;
        DrawCard(new Rect(x, y, w, h));

        GUI.color = crate.accentColor;
        GUI.DrawTexture(new Rect(x, y, w, 4f * scale), Texture2D.whiteTexture);
        GUI.color = prev;

        GUI.Label(new Rect(x + 24f * scale, y + 18f * scale, w - 48f * scale, 34f * scale),
            crate.displayName + "  /  İÇERİK", headingStyle);
        GUI.Label(new Rect(x + 24f * scale, y + 52f * scale, w - 48f * scale, 26f * scale),
            "Nadir %60  •  Epik %28  •  Efsanevi %12  (Zaten sahip olunan eşyada kredi iadesi verilir)", mutedStyle);

        float padX = 24f * scale;
        float cardGap = 14f * scale;
        int cols = Mathf.Max(1, pool.Count);
        float itemW = (w - padX * 2f - cardGap * (cols - 1)) / cols;
        float itemY = y + 92f * scale;
        float itemH = 212f * scale;

        for (int i = 0; i < pool.Count; i++)
        {
            AOTCosmeticItem item = pool[i];
            float ix = x + padX + i * (itemW + cardGap);
            Color rarityCol = AOTCosmetics.GetRarityColor(item.rarity);
            bool owned = AOTCosmetics.IsOwned(item.id);

            DrawCard(new Rect(ix, itemY, itemW, itemH));
            GUI.color = rarityCol;
            GUI.DrawTexture(new Rect(ix, itemY, itemW, 3f * scale), Texture2D.whiteTexture);
            GUI.color = prev;

            float sw = Mathf.Min(itemW - 24f * scale, 100f * scale);
            DrawCosmeticSwatch(new Rect(ix + (itemW - sw) * 0.5f, itemY + 14f * scale, sw, sw), item, rarityCol);

            GUIStyle centerName = new GUIStyle(bodyStyle)
            {
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * scale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.Label(new Rect(ix + 6f * scale, itemY + 122f * scale, itemW - 12f * scale, 26f * scale), item.displayName, centerName);

            GUIStyle rarityStyle = new GUIStyle(mutedStyle)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * scale)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.color = rarityCol;
            GUI.Label(new Rect(ix + 6f * scale, itemY + 148f * scale, itemW - 12f * scale, 22f * scale),
                AOTCosmetics.GetRarityName(item.rarity), rarityStyle);
            GUI.color = owned ? new Color(0.36f, 0.90f, 0.48f, 1f) : new Color(0.75f, 0.78f, 0.84f, 0.9f);
            GUI.Label(new Rect(ix + 6f * scale, itemY + 174f * scale, itemW - 12f * scale, 22f * scale),
                owned ? "SAHİPSİN ✓" : "ÇIKMADI", rarityStyle);
            GUI.color = prev;
        }

        if (MenuButton("KAPAT", new Rect(x + (w - 180f * scale) * 0.5f, y + h - 62f * scale, 180f * scale, 42f * scale), true, scale))
            showCrateContents = false;
    }

    void DrawInventory(float scale)
    {
        bool prevEnabled = GUI.enabled;
        if (showCrateContents || crateAnimating || crateResultVisible) GUI.enabled = false;

        float x = Screen.width * 0.13f;
        float y = Screen.height * 0.27f;
        float totalW = Screen.width * 0.74f;
        float panelH = Screen.height * 0.51f;
        float gap = 22f * scale;
        float leftW = totalW * 0.58f;
        float rightW = totalW - leftW - gap;
        float rx = x + leftW + gap;

        GUI.Label(new Rect(x, y - 42f * scale, 500f * scale, 36f * scale), "INVENTORY  /  ENVANTER", headingStyle);

        // Left side: square grid with owned crates first, then cosmetic items in acquisition order
        DrawCard(new Rect(x, y, leftW, panelH));

        var ownedCrates = new List<AOTCrateDefinition>();
        for (int i = 0; i < AOTCosmetics.AllCrates.Length; i++)
        {
            if (AOTCosmetics.GetCrateCount(AOTCosmetics.AllCrates[i].type) > 0)
                ownedCrates.Add(AOTCosmetics.AllCrates[i]);
        }

        List<AOTCosmeticItem> owned = AOTCosmetics.GetOwnedItems();
        int entryCount = ownedCrates.Count + owned.Count;

        if (selectedInventoryIsCrate)
        {
            if (AOTCosmetics.GetCrateCount(selectedInventoryCrateType) <= 0)
                selectedInventoryIsCrate = false;
        }
        if (!selectedInventoryIsCrate && (string.IsNullOrEmpty(selectedInventoryItemId) || !AOTCosmetics.IsOwned(selectedInventoryItemId)))
        {
            if (ownedCrates.Count > 0)
            {
                selectedInventoryIsCrate = true;
                selectedInventoryCrateType = ownedCrates[0].type;
            }
            else if (owned.Count > 0)
            {
                selectedInventoryItemId = owned[0].id;
            }
        }

        const int cols = 4;
        float pad = 18f * scale;
        float slotGap = 14f * scale;
        float slotSize = Mathf.Floor((leftW - pad * 2f - slotGap * (cols - 1)) / cols);
        float maxSlotsVisible = Mathf.Max(cols, Mathf.Floor((panelH - pad * 2f) / (slotSize + slotGap)) * cols);
        int totalSlots = Mathf.Max((int)maxSlotsVisible, ((entryCount + cols - 1) / cols) * cols);

        for (int i = 0; i < totalSlots; i++)
        {
            int col = i % cols;
            int row = i / cols;
            float sx = x + pad + col * (slotSize + slotGap);
            float sy = y + pad + row * (slotSize + slotGap);
            if (sy + slotSize > y + panelH - pad + 2f)
                break;

            Rect slotRect = new Rect(sx, sy, slotSize, slotSize);
            if (i < ownedCrates.Count)
            {
                AOTCrateDefinition crate = ownedCrates[i];
                int count = AOTCosmetics.GetCrateCount(crate.type);
                bool selected = selectedInventoryIsCrate && selectedInventoryCrateType == crate.type;
                Color border = selected ? new Color(1f, 0.88f, 0.42f, 1f) : crate.accentColor;

                Color prev = GUI.color;
                GUI.color = border;
                GUI.DrawTexture(slotRect, Texture2D.whiteTexture);
                GUI.color = new Color(0.09f, 0.10f, 0.13f, 1f);
                GUI.DrawTexture(new Rect(sx + 2.5f, sy + 2.5f, slotSize - 5f, slotSize - 5f), Texture2D.whiteTexture);
                GUI.color = new Color(crate.accentColor.r, crate.accentColor.g, crate.accentColor.b, 0.14f);
                GUI.DrawTexture(new Rect(sx + 4f, sy + 18f * scale, slotSize - 8f, slotSize - 42f * scale), Texture2D.whiteTexture);
                float iconSize = slotSize * 0.58f;
                DrawCrateIcon(new Rect(sx + (slotSize - iconSize) * 0.5f, sy + (slotSize - iconSize) * 0.44f, iconSize, iconSize * 0.80f), crate.accentColor);
                GUI.color = Color.white;

                GUIStyle badgeStyle = new GUIStyle(mutedStyle)
                {
                    fontSize = Mathf.Max(9, Mathf.RoundToInt(10f * scale)),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperLeft
                };
                GUI.Label(new Rect(sx + 6f * scale, sy + 5f * scale, 48f * scale, 16f * scale), "KASA", badgeStyle);

                GUIStyle countStyle = new GUIStyle(bodyStyle)
                {
                    fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * scale)),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperRight
                };
                GUI.Label(new Rect(sx + slotSize - 38f * scale, sy + 5f * scale, 32f * scale, 18f * scale), "x" + count, countStyle);

                GUI.color = new Color(0f, 0f, 0f, 0.72f);
                GUI.DrawTexture(new Rect(sx + 3f * scale, sy + slotSize - 24f * scale, slotSize - 6f * scale, 21f * scale), Texture2D.whiteTexture);
                GUI.color = prev;
                GUIStyle nameStyle = new GUIStyle(bodyStyle)
                {
                    fontSize = Mathf.Max(9, Mathf.RoundToInt(10f * scale)),
                    alignment = TextAnchor.MiddleCenter
                };
                GUI.Label(new Rect(sx + 4f * scale, sy + slotSize - 24f * scale, slotSize - 8f * scale, 21f * scale),
                    crate.category == AOTCosmeticCategory.GasTrail ? "Gaz Kasası" : "Kılıç Kasası", nameStyle);

                if (GUI.Button(slotRect, GUIContent.none, GUIStyle.none))
                {
                    selectedInventoryIsCrate = true;
                    selectedInventoryCrateType = crate.type;
                }
            }
            else if (i - ownedCrates.Count < owned.Count)
            {
                AOTCosmeticItem item = owned[i - ownedCrates.Count];
                bool selected = !selectedInventoryIsCrate && item.id == selectedInventoryItemId;
                bool equipped = AOTCosmetics.IsEquipped(item.id);
                Color rarityCol = AOTCosmetics.GetRarityColor(item.rarity);

                DrawCosmeticSwatch(slotRect, item, selected ? new Color(1f, 0.88f, 0.42f, 1f) : rarityCol);

                GUIStyle badgeStyle = new GUIStyle(mutedStyle)
                {
                    fontSize = Mathf.Max(9, Mathf.RoundToInt(10f * scale)),
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.UpperLeft
                };
                Color prev = GUI.color;
                GUI.color = new Color(0f, 0f, 0f, 0.65f);
                GUI.DrawTexture(new Rect(sx + 4f * scale, sy + 4f * scale, 40f * scale, 16f * scale), Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(new Rect(sx + 7f * scale, sy + 4f * scale, 38f * scale, 16f * scale),
                    item.category == AOTCosmeticCategory.GasTrail ? "GAZ" : "KILIÇ", badgeStyle);

                if (equipped)
                {
                    GUI.color = new Color(0.24f, 0.72f, 0.36f, 0.92f);
                    GUI.DrawTexture(new Rect(sx + slotSize - 22f * scale, sy + 4f * scale, 18f * scale, 18f * scale), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                    GUIStyle checkStyle = new GUIStyle(bodyStyle)
                    {
                        fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * scale)),
                        fontStyle = FontStyle.Bold,
                        alignment = TextAnchor.MiddleCenter
                    };
                    GUI.Label(new Rect(sx + slotSize - 22f * scale, sy + 4f * scale, 18f * scale, 18f * scale), "✓", checkStyle);
                }

                GUI.color = new Color(0f, 0f, 0f, 0.72f);
                GUI.DrawTexture(new Rect(sx + 3f * scale, sy + slotSize - 22f * scale, slotSize - 6f * scale, 19f * scale), Texture2D.whiteTexture);
                GUI.color = prev;
                GUIStyle nameStyle = new GUIStyle(bodyStyle)
                {
                    fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * scale)),
                    alignment = TextAnchor.MiddleCenter
                };
                GUI.Label(new Rect(sx + 4f * scale, sy + slotSize - 22f * scale, slotSize - 8f * scale, 19f * scale),
                    item.displayName, nameStyle);

                if (GUI.Button(slotRect, GUIContent.none, GUIStyle.none))
                {
                    selectedInventoryIsCrate = false;
                    selectedInventoryItemId = item.id;
                }
            }
            else
            {
                Color prev = GUI.color;
                GUI.color = new Color(0.08f, 0.09f, 0.11f, 0.55f);
                GUI.DrawTexture(slotRect, Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, 0.08f);
                GUI.DrawTexture(new Rect(sx, sy, slotSize, 1f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(sx, sy + slotSize - 1f, slotSize, 1f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(sx, sy, 1f, slotSize), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(sx + slotSize - 1f, sy, 1f, slotSize), Texture2D.whiteTexture);
                GUI.color = prev;
            }
        }

        // Right side: selected crate or cosmetic details
        DrawCard(new Rect(rx, y, rightW, panelH));
        if (selectedInventoryIsCrate)
        {
            AOTCrateDefinition selCrate = AOTCosmetics.GetCrate(selectedInventoryCrateType);
            int selCount = AOTCosmetics.GetCrateCount(selectedInventoryCrateType);
            Color prev = GUI.color;
            GUI.color = selCrate.accentColor;
            GUI.DrawTexture(new Rect(rx, y, rightW, 4f * scale), Texture2D.whiteTexture);
            GUI.color = prev;

            GUI.Label(new Rect(rx + 22f * scale, y + 18f * scale, rightW - 44f * scale, 34f * scale),
                selCrate.displayName, headingStyle);

            float previewBoxW = rightW - 44f * scale;
            float previewBoxH = 122f * scale;
            float previewBoxX = rx + 22f * scale;
            float previewBoxY = y + 58f * scale;
            GUI.color = new Color(0.06f, 0.07f, 0.09f, 0.92f);
            GUI.DrawTexture(new Rect(previewBoxX, previewBoxY, previewBoxW, previewBoxH), Texture2D.whiteTexture);
            GUI.color = new Color(selCrate.accentColor.r, selCrate.accentColor.g, selCrate.accentColor.b, 0.16f);
            GUI.DrawTexture(new Rect(previewBoxX + 3f, previewBoxY + 3f, previewBoxW - 6f, previewBoxH - 6f), Texture2D.whiteTexture);
            float bigIconW = 108f * scale;
            float bigIconH = 82f * scale;
            DrawCrateIcon(new Rect(previewBoxX + (previewBoxW - bigIconW) * 0.5f, previewBoxY + (previewBoxH - bigIconH) * 0.5f, bigIconW, bigIconH), selCrate.accentColor);
            GUI.color = prev;

            GUI.Label(new Rect(rx + 22f * scale, y + 188f * scale, rightW - 44f * scale, 26f * scale),
                "ADET  /  x" + selCount, bodyStyle);
            GUI.Label(new Rect(rx + 22f * scale, y + 216f * scale, rightW - 44f * scale, 52f * scale),
                selCrate.description, mutedStyle);
            GUI.Label(new Rect(rx + 22f * scale, y + 272f * scale, rightW - 44f * scale, 28f * scale),
                "Nadir %60  •  Epik %28  •  Efsanevi %12", bodyStyle);

            float invBtnAreaW = rightW - 44f * scale;
            float invInfoW = 112f * scale;
            float invOpenW = invBtnAreaW - invInfoW - 10f * scale;
            if (MenuButton("KASAYI AÇ",
                new Rect(rx + 22f * scale, y + panelH - 72f * scale, invOpenW, 48f * scale), true, scale, selCount > 0))
            {
                StartCrateOpenAnimation(selCrate.type);
            }
            if (MenuButton("İÇERİK",
                new Rect(rx + 22f * scale + invOpenW + 10f * scale, y + panelH - 72f * scale, invInfoW, 48f * scale), false, scale))
            {
                inspectCrateType = selCrate.type;
                showCrateContents = true;
            }
        }
        else
        {
            AOTCosmeticItem selectedItem = AOTCosmetics.GetById(selectedInventoryItemId);
            if (selectedItem != null)
            {
                Color rarityCol = AOTCosmetics.GetRarityColor(selectedItem.rarity);
                float previewW = rightW - 44f * scale;
                float previewH = 128f * scale;
                DrawCosmeticSwatch(new Rect(rx + 22f * scale, y + 22f * scale, previewW, previewH), selectedItem, rarityCol);

                GUI.Label(new Rect(rx + 22f * scale, y + 166f * scale, rightW - 44f * scale, 36f * scale),
                    selectedItem.displayName, headingStyle);

                Color prevCol = GUI.color;
                GUI.color = rarityCol;
                GUI.Label(new Rect(rx + 22f * scale, y + 202f * scale, rightW - 44f * scale, 26f * scale),
                    AOTCosmetics.GetRarityName(selectedItem.rarity) + "  •  " + AOTCosmetics.GetCategoryName(selectedItem.category), bodyStyle);
                GUI.color = prevCol;

                GUI.Label(new Rect(rx + 22f * scale, y + 236f * scale, rightW - 44f * scale, 70f * scale),
                    selectedItem.description, mutedStyle);

                bool isEq = AOTCosmetics.IsEquipped(selectedItem.id);
                if (MenuButton(isEq ? "KUŞANILDI" : "KUŞAN",
                    new Rect(rx + 22f * scale, y + panelH - 72f * scale, rightW - 44f * scale, 48f * scale), !isEq, scale, !isEq))
                {
                    AOTCosmetics.Equip(selectedItem.id);
                }
            }
        }

        if (MenuButton("BACK", new Rect(x, Screen.height * 0.82f, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
        if (MenuButton("MARKET", new Rect(x + 186f * scale, Screen.height * 0.82f, 180f * scale, 44f * scale), false, scale)) page = Page.Market;

        GUI.enabled = prevEnabled;
        if (showCrateContents) DrawCrateContentsDialog(scale);
        else if (crateAnimating || crateResultVisible) DrawCrateAnimationOverlay(scale);
    }

    void DrawCrateIcon(Rect rect, Color accentColor)
    {
        Color prev = GUI.color;
        float x = rect.x;
        float y = rect.y;
        float w = rect.width;
        float h = rect.height;

        // Soft drop shadow
        GUI.color = new Color(0f, 0f, 0f, 0.45f);
        GUI.DrawTexture(new Rect(x + w * 0.06f, y + h * 0.90f, w * 0.88f, h * 0.12f), Texture2D.whiteTexture);

        // Main lower crate body
        float lidH = h * 0.30f;
        float bodyY = y + lidH - h * 0.02f;
        float bodyH = h - lidH;
        float bodyX = x + w * 0.04f;
        float bodyW = w * 0.92f;

        // Outer metallic trim of body
        GUI.color = new Color(0.28f, 0.31f, 0.37f, 1f);
        GUI.DrawTexture(new Rect(bodyX, bodyY, bodyW, bodyH), Texture2D.whiteTexture);
        // Recessed wooden/dark steel panel
        GUI.color = new Color(0.14f, 0.16f, 0.20f, 1f);
        float pad = Mathf.Max(2f, w * 0.06f);
        GUI.DrawTexture(new Rect(bodyX + pad, bodyY + pad * 0.7f, bodyW - pad * 2f, bodyH - pad * 1.4f), Texture2D.whiteTexture);
        // Horizontal slat lines for crate feel
        GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.9f);
        GUI.DrawTexture(new Rect(bodyX + pad, bodyY + bodyH * 0.38f, bodyW - pad * 2f, Mathf.Max(1.5f, h * 0.028f)), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(bodyX + pad, bodyY + bodyH * 0.68f, bodyW - pad * 2f, Mathf.Max(1.5f, h * 0.028f)), Texture2D.whiteTexture);

        // Crate lid (slightly wider overhang)
        GUI.color = new Color(0.36f, 0.40f, 0.47f, 1f);
        GUI.DrawTexture(new Rect(x, y, w, lidH), Texture2D.whiteTexture);
        // Top bevel highlight
        GUI.color = new Color(0.58f, 0.63f, 0.72f, 0.55f);
        GUI.DrawTexture(new Rect(x + 2f, y + 2f, w - 4f, Mathf.Max(2f, lidH * 0.24f)), Texture2D.whiteTexture);
        // Lid bottom seam shadow
        GUI.color = new Color(0.05f, 0.06f, 0.08f, 0.92f);
        GUI.DrawTexture(new Rect(x, y + lidH - Mathf.Max(2f, h * 0.04f), w, Mathf.Max(2f, h * 0.04f)), Texture2D.whiteTexture);

        // Glowing accent stripe across lid & body sides
        float strapW = Mathf.Max(4f, w * 0.11f);
        float leftStrapX = x + w * 0.18f;
        float rightStrapX = x + w * 0.82f - strapW;
        GUI.color = Color.Lerp(accentColor, Color.white, 0.10f);
        GUI.DrawTexture(new Rect(leftStrapX, y + 1f, strapW, h - 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rightStrapX, y + 1f, strapW, h - 2f), Texture2D.whiteTexture);
        // Accent trim bar along upper lid
        GUI.color = new Color(accentColor.r, accentColor.g, accentColor.b, 0.85f);
        GUI.DrawTexture(new Rect(x + w * 0.08f, y + lidH * 0.36f, w * 0.84f, Mathf.Max(2f, h * 0.055f)), Texture2D.whiteTexture);

        // Corner rivets
        float rSize = Mathf.Max(2f, w * 0.045f);
        GUI.color = new Color(0.86f, 0.89f, 0.94f, 0.85f);
        GUI.DrawTexture(new Rect(bodyX + rSize * 0.6f, bodyY + bodyH - rSize * 1.6f, rSize, rSize), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(bodyX + bodyW - rSize * 1.6f, bodyY + bodyH - rSize * 1.6f, rSize, rSize), Texture2D.whiteTexture);

        // Central metallic clasp / lock plate
        float claspW = w * 0.24f;
        float claspH = h * 0.28f;
        float claspX = x + (w - claspW) * 0.5f;
        float claspY = y + lidH - claspH * 0.38f;
        GUI.color = new Color(0.84f, 0.72f, 0.34f, 1f);
        GUI.DrawTexture(new Rect(claspX, claspY, claspW, claspH), Texture2D.whiteTexture);
        GUI.color = new Color(0.14f, 0.13f, 0.10f, 1f);
        GUI.DrawTexture(new Rect(claspX + 2f, claspY + 2f, claspW - 4f, claspH - 4f), Texture2D.whiteTexture);
        // Glowing keyhole/core dot matching crate color
        float coreS = Mathf.Max(3f, claspW * 0.38f);
        GUI.color = accentColor;
        GUI.DrawTexture(new Rect(claspX + (claspW - coreS) * 0.5f, claspY + (claspH - coreS) * 0.5f, coreS, coreS), Texture2D.whiteTexture);

        GUI.color = prev;
    }

    void DrawCosmeticSwatch(Rect rect, AOTCosmeticItem item, Color borderColor)
    {
        Color prev = GUI.color;
        GUI.color = borderColor;
        GUI.DrawTexture(rect, Texture2D.whiteTexture);

        Rect inner = new Rect(rect.x + 2.5f, rect.y + 2.5f, rect.width - 5f, rect.height - 5f);
        GUI.color = new Color(0.08f, 0.09f, 0.11f, 1f);
        GUI.DrawTexture(inner, Texture2D.whiteTexture);

        float halfW = inner.width * 0.5f;
        Color leftCol = new Color(item.primaryColor.r, item.primaryColor.g, item.primaryColor.b, 1f);
        Color rightCol = new Color(item.secondaryColor.r, item.secondaryColor.g, item.secondaryColor.b, 1f);
        if (item.secondaryColor.a <= 0.01f)
            rightCol = Color.Lerp(leftCol, new Color(0.08f, 0.09f, 0.11f, 1f), 0.35f);

        GUI.color = leftCol;
        GUI.DrawTexture(new Rect(inner.x, inner.y, halfW, inner.height), Texture2D.whiteTexture);
        GUI.color = rightCol;
        GUI.DrawTexture(new Rect(inner.x + halfW, inner.y, halfW, inner.height), Texture2D.whiteTexture);
        GUI.color = prev;
    }

    void DrawMissions(float scale)
    {
        float x = Screen.width * 0.13f;
        float y = Screen.height * 0.25f;
        GUI.Label(new Rect(x, y - 42f * scale, 350f * scale, 36f * scale), "MISSION CLASS", headingStyle);
        for (int i = 0; i < Ranks.Length; i++)
        {
            AOTMissionRank rank = Ranks[i];
            bool unlocked = AOTProgression.IsMissionUnlocked(rank);
            int reqGrade = AOTProgression.GetRequiredGrade(rank);
            int reqLevel = AOTSkillSystem.GetRequiredLevel(rank);
            string label = RankLabels[i] + (unlocked ? "" : "   KİLİTLİ  /  " + AOTProgression.GetGradeName(reqGrade) + " • LVL " + reqLevel);
            if (MenuButton(label, new Rect(x, y + i * 58f * scale, 390f * scale, 47f * scale), selectedRank == rank, scale, unlocked))
                selectedRank = rank;
        }

        float rx = Screen.width * 0.57f;
        GUI.Label(new Rect(rx, y - 42f * scale, 400f * scale, 36f * scale), "OPERATION BRIEF", headingStyle);
        DrawCard(new Rect(rx, y, Screen.width * 0.27f, Screen.height * 0.44f));
        GUI.Label(new Rect(rx + 24f * scale, y + 20f * scale, 430f * scale, 44f * scale), "SHIGANSHINA DISTRICT", headingStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 70f * scale, 430f * scale, 36f * scale), "CLASS  /  " + RankLabels[(int)selectedRank], bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 111f * scale, 430f * scale, 36f * scale), "TITANS  /  " + AOTProgression.GetTitanCountRangeLabel(selectedRank), bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 152f * scale, 430f * scale, 36f * scale),
            "ÖDÜL / TİTAN  /  " + AOTSkillSystem.GetXpPerTitan(selectedRank) + " XP • " + AOTSkillSystem.GetCreditsPerTitan(selectedRank) + " CR", bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 193f * scale, 430f * scale, 36f * scale), "RESUPPLY  /  " + AOTProgression.GetSupplyCount(selectedRank), bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 234f * scale, 450f * scale, 54f * scale),
            "GEREKLİ  /  " + AOTProgression.GetGradeName(AOTProgression.GetRequiredGrade(selectedRank)) + "  •  LVL " + AOTSkillSystem.GetRequiredLevel(selectedRank), mutedStyle);
        string partyBlockMessage = string.Empty;
        bool partyEligible = !AOTMultiplayer.IsConnected ||
                             (AOTMultiplayer.IsHost && AOTMultiplayer.AreAllPartyMembersEligibleForMission(selectedRank, out partyBlockMessage));
        if (AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost && !partyEligible)
        {
            Color prevColor = GUI.color;
            GUI.color = new Color(1f, 0.45f, 0.40f, 1f);
            GUI.Label(new Rect(rx, y + 275f * scale, Screen.width * 0.34f, 34f * scale), partyBlockMessage, mutedStyle);
            GUI.color = prevColor;
        }
        else
        {
            AOTMultiplayer.DrawMissionPartyHint(scale,
                new Rect(rx, y + 275f * scale, Screen.width * 0.34f, 34f * scale));
        }
        bool canDeploy = AOTProgression.IsMissionUnlocked(selectedRank) && partyEligible;
        if (MenuButton(AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost ? "WAIT FOR LEADER" : "DEPLOY",
            new Rect(rx + 24f * scale, y + 320f * scale, 250f * scale, 56f * scale), true, scale, canDeploy))
            StartMission();
        if (MenuButton("BACK", new Rect(Screen.width * 0.13f, Screen.height * 0.82f, 170f * scale, 45f * scale), false, scale)) page = Page.Main;
    }

    void DrawEquipment(float scale)
    {
        float x = Screen.width * 0.17f;
        float y = Screen.height * 0.25f;
        GUI.Label(new Rect(x, y - 42f * scale, 800f * scale, 36f * scale), "EQUIPMENT DEVELOPMENT  /  " + AOTProgression.Currency + " CREDITS", headingStyle);
        AOTGearStat[] stats = { AOTGearStat.ODMdamage, AOTGearStat.ODMrange, AOTGearStat.ODMgas, AOTGearStat.BladeDurability };
        string[] labels = { "ODM DAMAGE", "ODM RANGE", "ODM GAS", "BLADE DURABILITY" };
        string[] details = { "Increases valid nape strike damage.", "Extends hook reach.", "Increases gas capacity.", "Increases successful blade strikes before reload." };
        for (int i = 0; i < stats.Length; i++)
        {
            float cardY = y + i * 76f * scale;
            int grade = AOTProgression.GetGrade(stats[i]);
            bool isMax = grade >= AOTProgression.HighestGrade;
            string numericText;
            switch (stats[i])
            {
                case AOTGearStat.ODMdamage:
                    int curDmgPct = grade * 8;
                    int nextDmgPct = (grade + 1) * 8;
                    numericText = isMax
                        ? "x" + (1f + curDmgPct / 100f).ToString("0.00") + " (+" + curDmgPct + "% MAX)"
                        : "x" + (1f + curDmgPct / 100f).ToString("0.00") + " (+" + curDmgPct + "%)  →  x" + (1f + nextDmgPct / 100f).ToString("0.00") + " (+" + nextDmgPct + "%)";
                    break;
                case AOTGearStat.ODMrange:
                    int curRngPct = grade * 6;
                    int nextRngPct = (grade + 1) * 6;
                    numericText = isMax
                        ? "x" + (1f + curRngPct / 100f).ToString("0.00") + " (+" + curRngPct + "% MAX)"
                        : "x" + (1f + curRngPct / 100f).ToString("0.00") + " (+" + curRngPct + "%)  →  x" + (1f + nextRngPct / 100f).ToString("0.00") + " (+" + nextRngPct + "%)";
                    break;
                case AOTGearStat.ODMgas:
                    int curGasPct = grade * 5;
                    int nextGasPct = (grade + 1) * 5;
                    numericText = isMax
                        ? "x" + (1f + curGasPct / 100f).ToString("0.00") + " (+" + curGasPct + "% MAX)"
                        : "x" + (1f + curGasPct / 100f).ToString("0.00") + " (+" + curGasPct + "%)  →  x" + (1f + nextGasPct / 100f).ToString("0.00") + " (+" + nextGasPct + "%)";
                    break;
                default:
                    int curUses = AOTProgression.GetBladeDurability();
                    int nextUses = 9 + (grade + 1) * 2;
                    numericText = isMax
                        ? curUses + " Vuruş (MAX)"
                        : curUses + " Vuruş  →  " + nextUses + " Vuruş";
                    break;
            }
            DrawCard(new Rect(x, cardY, Screen.width * 0.66f, 64f * scale));
            GUI.Label(new Rect(x + 18f * scale, cardY + 8f * scale, 280f * scale, 28f * scale), labels[i], headingStyle);
            GUI.Label(new Rect(x + 18f * scale, cardY + 35f * scale, Screen.width * 0.44f, 23f * scale), details[i] + "  •  " + numericText, mutedStyle);
            GUI.Label(new Rect(x + Screen.width * 0.48f, cardY + 17f * scale, 100f * scale, 32f * scale),
                AOTProgression.GetGradeName(grade), headingStyle);
            int price = AOTProgression.GetUpgradePrice();
            bool available = AOTProgression.CanUpgrade(stats[i]);
            if (MenuButton("UPGRADE  /  " + price, new Rect(x + Screen.width * 0.55f, cardY + 13f * scale, 180f * scale, 40f * scale), false, scale, available))
                AOTProgression.TryUpgrade(stats[i]);
        }
        GUI.Label(new Rect(x, y + 322f * scale, 820f * scale, 34f * scale),
            "OVERALL GEAR  /  " + AOTProgression.OverallGradeName + "     •     Upgrade the lowest grade attribute to advance.", mutedStyle);
        if (MenuButton("BACK", new Rect(x, y + 374f * scale, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
    }

    void DrawSkillTree(float scale)
    {
        float shellLeft = Screen.width * 0.085f;
        float shellRight = Screen.width * 0.915f;
        float totalW = shellRight - shellLeft;
        float topY = Screen.height * 0.205f;
        float contentH = Screen.height * 0.70f;
        bool interactive = !showSlotPicker && !showResetConfirm;

        // Compact AOTR left tab strip (no bulky 3-column right panel!)
        float leftW = Mathf.Clamp(totalW * 0.19f, 180f * scale, 240f * scale);
        float gap = 18f * scale;
        float treeX = shellLeft + leftW + gap;
        float treeW = Mathf.Max(320f, totalW - leftW - gap);

        float tabY = topY;
        float tabH = 42f * scale;
        float tabGap = 8f * scale;

        MenuButton("SKILLS  [" + AOTSkillSystem.SkillPoints + " SP]",
            new Rect(shellLeft, tabY, leftW, tabH), true, scale, interactive);
        tabY += tabH + tabGap;

        if (MenuButton("UPGRADES  [" + AOTProgression.OverallGradeName + "]",
                new Rect(shellLeft, tabY, leftW, tabH), false, scale, interactive))
            page = Page.Equipment;
        tabY += tabH + tabGap;

        bool canReset = AOTSkillSystem.CanResetSkills();
        if (MenuButton("RESET  [" + AOTSkillSystem.SkillResetCost + " CR]",
                new Rect(shellLeft, tabY, leftW, tabH), false, scale, interactive))
        {
            if (AOTSkillSystem.GetTotalSpentSkillPoints() <= 0)
                ShowSkillTreeFeedback("SIFIRLANACAK AÇIK BECERİ YOK");
            else if (AOTProgression.Currency < AOTSkillSystem.SkillResetCost)
                ShowSkillTreeFeedback("YETERSİZ CREDIT (" + AOTSkillSystem.SkillResetCost + " CR GEREKLİ)");
            else
                showResetConfirm = true;
        }
        tabY += tabH + tabGap * 2f;

        // Compact Active Slots (1-5)
        GUI.Label(new Rect(shellLeft, tabY, leftW, 20f * scale), "ACTIVE SLOTS (1–5)", mutedStyle);
        tabY += 22f * scale;
        for (int s = 0; s < AOTSkillSystem.ActiveSlotCount; s++)
        {
            bool filled = AOTSkillSystem.TryGetSlotSkill(s, out AOTSkillId sid);
            string slotLabel = (s + 1) + "  •  BOŞ";
            if (filled)
            {
                AOTSkillDefinition sdef = AOTSkillSystem.GetDefinition(sid);
                slotLabel = (s + 1) + "  •  " + (sdef != null ? sdef.Name : "?");
            }
            if (MenuButton(slotLabel, new Rect(shellLeft, tabY, leftW, 32f * scale), filled, scale, interactive && filled))
            {
                selectedSkillId = sid;
                slotPickerSkillId = sid;
                showSlotPicker = true;
            }
            tabY += 37f * scale;
        }

        if (MenuButton("BACK", new Rect(shellLeft, topY + contentH - 44f * scale, leftW, 44f * scale), false, scale, interactive))
            page = Page.Main;

        // --- WIDE DUAL-COLUMN VERTICAL SCROLLABLE SKILL TREE (BOTH PASSIVE & ACTIVE STRAIGHT DOWN) ---
        float detailBarH = 92f * scale;
        Rect viewport = new Rect(treeX, topY, treeW, contentH - detailBarH - 10f * scale);
        float canvasH = 2030f * scale;
        float maxScroll = Mathf.Max(0f, canvasH - viewport.height);

        // Mouse wheel scrolls ONLY inside the Skill Tree viewport when no modal is open.
        Event e = Event.current;
        if (interactive && e != null && e.type == EventType.ScrollWheel && viewport.Contains(e.mousePosition))
        {
            skillTreeScrollY = Mathf.Clamp(skillTreeScrollY + e.delta.y * 44f * scale, 0f, maxScroll);
            e.Use();
        }
        skillTreeScrollY = Mathf.Clamp(skillTreeScrollY, 0f, maxScroll);

        // Subtle open dark backdrop
        GUI.color = new Color(0.018f, 0.02f, 0.025f, 0.80f);
        GUI.DrawTexture(viewport, Texture2D.whiteTexture);
        GUI.color = new Color(0.75f, 0.56f, 0.28f, 0.30f);
        float fb = Mathf.Max(1f, 1.5f * scale);
        GUI.DrawTexture(new Rect(viewport.x, viewport.y, viewport.width, fb), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(viewport.x, viewport.yMax - fb, viewport.width, fb), Texture2D.whiteTexture);
        GUI.color = Color.white;

        hoveredSkillId = null;
        // BeginScrollView clips both nodes AND lines cleanly — zero overflow outside viewport!
        Vector2 scrollVec = new Vector2(0f, skillTreeScrollY);
        scrollVec = GUI.BeginScrollView(viewport, scrollVec, new Rect(0f, 0f, treeW - 18f * scale, canvasH), false, false, GUIStyle.none, GUIStyle.none);
        skillTreeScrollY = scrollVec.y;

        float innerW = treeW - 18f * scale;
        float passiveX = innerW * 0.28f;
        float activeX = innerW * 0.72f;

        GUIStyle branchHdr = new GUIStyle(headingStyle)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = Mathf.Max(13, Mathf.RoundToInt(17f * scale))
        };
        GUI.Label(new Rect(passiveX - 130f * scale, 22f * scale, 260f * scale, 28f * scale), "PASSIVE SKILLS", branchHdr);
        GUI.Label(new Rect(activeX - 130f * scale, 22f * scale, 260f * scale, 28f * scale), "ACTIVE SKILLS", branchHdr);

        // Subtle vertical divider between Passive and Active columns
        GUI.color = new Color(0.75f, 0.56f, 0.28f, 0.16f);
        GUI.DrawTexture(new Rect(innerW * 0.5f, 26f * scale, 1f, canvasH - 60f * scale), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // Passive Skills — straight vertical line downward (no side branches!)
        Vector2 pStrongPrep = new Vector2(passiveX, 140f * scale);
        Vector2 pFastReload = new Vector2(passiveX, 345f * scale);
        Vector2 pSavior = new Vector2(passiveX, 550f * scale);
        Vector2 pGasSaver = new Vector2(passiveX, 755f * scale);
        Vector2 pTitanSense = new Vector2(passiveX, 975f * scale);
        Vector2 pAutoNape = new Vector2(passiveX, 1195f * scale);
        Vector2 pAutoReload = new Vector2(passiveX, 1415f * scale);
        Vector2 pSupplyHeal = new Vector2(passiveX, 1635f * scale);
        Vector2 pGhost = new Vector2(passiveX, 1855f * scale);

        DrawStraightVerticalLine(passiveX, pStrongPrep.y, pFastReload.y, AOTSkillSystem.IsUnlocked(AOTSkillId.StrongPreparation), scale);
        DrawStraightVerticalLine(passiveX, pFastReload.y, pSavior.y, AOTSkillSystem.IsUnlocked(AOTSkillId.FastReload), scale);
        DrawStraightVerticalLine(passiveX, pSavior.y, pGasSaver.y, AOTSkillSystem.IsUnlocked(AOTSkillId.Savior), scale);
        DrawStraightVerticalLine(passiveX, pGasSaver.y, pTitanSense.y, AOTSkillSystem.IsUnlocked(AOTSkillId.GasSaver), scale);
        DrawStraightVerticalLine(passiveX, pTitanSense.y, pAutoNape.y, AOTSkillSystem.IsUnlocked(AOTSkillId.TitanSense), scale);
        DrawStraightVerticalLine(passiveX, pAutoNape.y, pAutoReload.y, AOTSkillSystem.IsUnlocked(AOTSkillId.AutoNapeLock), scale);
        DrawStraightVerticalLine(passiveX, pAutoReload.y, pSupplyHeal.y, AOTSkillSystem.IsUnlocked(AOTSkillId.AutoReload), scale);
        DrawStraightVerticalLine(passiveX, pSupplyHeal.y, pGhost.y, AOTSkillSystem.IsUnlocked(AOTSkillId.SupplyHeal), scale);

        DrawAOTRSkillNode(AOTSkillId.StrongPreparation, pStrongPrep, 128f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.FastReload, pFastReload, 108f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.Savior, pSavior, 108f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.GasSaver, pGasSaver, 108f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.TitanSense, pTitanSense, 134f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.AutoNapeLock, pAutoNape, 134f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.AutoReload, pAutoReload, 130f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.SupplyHeal, pSupplyHeal, 130f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.Ghost, pGhost, 130f * scale, false, scale, interactive);

        // Active Skills — straight vertical line downward
        Vector2 aWeakPoint = new Vector2(activeX, 140f * scale);
        Vector2 aBladeSwap = new Vector2(activeX, 395f * scale);
        Vector2 aInstantRevive = new Vector2(activeX, 665f * scale);
        Vector2 aSharpReflex = new Vector2(activeX, 940f * scale);
        Vector2 aDeadlyStrike = new Vector2(activeX, 1190f * scale);
        Vector2 aLastGas = new Vector2(activeX, 1420f * scale);
        Vector2 aLifeSupport = new Vector2(activeX, 1650f * scale);

        DrawStraightVerticalLine(activeX, aWeakPoint.y, aBladeSwap.y, AOTSkillSystem.IsUnlocked(AOTSkillId.WeakPointSense), scale);
        DrawStraightVerticalLine(activeX, aBladeSwap.y, aInstantRevive.y, AOTSkillSystem.IsUnlocked(AOTSkillId.EmergencyBladeSwap), scale);
        DrawStraightVerticalLine(activeX, aInstantRevive.y, aSharpReflex.y, AOTSkillSystem.IsUnlocked(AOTSkillId.InstantRevive), scale);
        DrawStraightVerticalLine(activeX, aSharpReflex.y, aDeadlyStrike.y, AOTSkillSystem.IsUnlocked(AOTSkillId.SharpReflex), scale);
        DrawStraightVerticalLine(activeX, aDeadlyStrike.y, aLastGas.y, AOTSkillSystem.IsUnlocked(AOTSkillId.DeadlyStrike), scale);
        DrawStraightVerticalLine(activeX, aLastGas.y, aLifeSupport.y, AOTSkillSystem.IsUnlocked(AOTSkillId.LastGas), scale);

        DrawAOTRSkillNode(AOTSkillId.WeakPointSense, aWeakPoint, 118f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.EmergencyBladeSwap, aBladeSwap, 118f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.InstantRevive, aInstantRevive, 132f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.SharpReflex, aSharpReflex, 142f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.DeadlyStrike, aDeadlyStrike, 136f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.LastGas, aLastGas, 130f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.LifeSupport, aLifeSupport, 134f * scale, true, scale, interactive);

        GUIStyle endNote = new GUIStyle(mutedStyle) { alignment = TextAnchor.MiddleCenter };
        GUI.Label(new Rect(0f, canvasH - 65f * scale, innerW, 24f * scale), "•  SCOUT REGIMENT MASTERY  •", endNote);
        GUI.EndScrollView();

        // Thin vertical gold scrollbar indicator
        if (maxScroll > 1f)
        {
            float barX = viewport.xMax - 8f * scale;
            float barH = viewport.height - 16f * scale;
            float barY = viewport.y + 8f * scale;
            float thumbRatio = Mathf.Clamp(viewport.height / canvasH, 0.16f, 0.9f);
            float thumbH = barH * thumbRatio;
            float thumbY = barY + (barH - thumbH) * (skillTreeScrollY / maxScroll);
            GUI.color = new Color(0.15f, 0.16f, 0.18f, 0.6f);
            GUI.DrawTexture(new Rect(barX, barY, 4f * scale, barH), Texture2D.whiteTexture);
            GUI.color = new Color(0.88f, 0.72f, 0.36f, 0.92f);
            GUI.DrawTexture(new Rect(barX, thumbY, 4f * scale, thumbH), Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUIStyle hintStyle = new GUIStyle(mutedStyle) { alignment = TextAnchor.MiddleRight, fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * scale)) };
            GUI.Label(new Rect(viewport.x, viewport.yMax - 22f * scale, viewport.width - 14f * scale, 20f * scale),
                "▲ ▼  Mouse tekerleği ile kaydır", hintStyle);
        }

        // --- COMPACT BOTTOM DETAIL BAR FOR SELECTED NODE ---
        Rect detailRect = new Rect(treeX, viewport.yMax + 10f * scale, treeW, detailBarH);
        DrawCard(detailRect);
        DrawSelectedSkillBottomBar(detailRect, scale, interactive);

        if (Time.unscaledTime < skillTreeFeedbackUntil && !string.IsNullOrEmpty(skillTreeFeedback))
        {
            float fw = Mathf.Min(460f * scale, treeW);
            Rect fr = new Rect(viewport.center.x - fw * 0.5f, topY + 10f * scale, fw, 32f * scale);
            GUI.DrawTexture(fr, darkTexture);
            GUIStyle fbStyle = new GUIStyle(headingStyle) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(12, Mathf.RoundToInt(14f * scale)) };
            GUI.Label(fr, skillTreeFeedback, fbStyle);
        }

        // Active skill slot picker modal
        if (showSlotPicker)
        {
            AOTSkillDefinition def = AOTSkillSystem.GetDefinition(slotPickerSkillId);
            float mw = 520f * scale;
            float mh = 230f * scale;
            Rect mr = new Rect((Screen.width - mw) * 0.5f, (Screen.height - mh) * 0.5f, mw, mh);
            GUI.DrawTexture(mr, darkTexture);
            DrawCard(mr);
            GUI.Label(new Rect(mr.x + 20f * scale, mr.y + 18f * scale, mw - 40f * scale, 32f * scale),
                "SLOT SEÇ  /  " + (def != null ? def.Name : ""), headingStyle);
            GUI.Label(new Rect(mr.x + 20f * scale, mr.y + 52f * scale, mw - 40f * scale, 28f * scale),
                "Bu aktif beceriyi hangi slota (1–5) yerleştirmek istiyorsun?", bodyStyle);

            float bw = (mw - 80f * scale) / 5f;
            for (int s = 0; s < AOTSkillSystem.ActiveSlotCount; s++)
            {
                bool occupied = AOTSkillSystem.TryGetSlotSkill(s, out AOTSkillId existing);
                string btnLabel = occupied && existing == slotPickerSkillId ? "[" + (s + 1) + "]" : (s + 1).ToString();
                if (MenuButton(btnLabel, new Rect(mr.x + 20f * scale + s * (bw + 10f * scale), mr.y + 98f * scale, bw, 46f * scale),
                        occupied && existing == slotPickerSkillId, scale))
                {
                    AOTSkillSystem.TryAssignSkillToSlot(slotPickerSkillId, s);
                    showSlotPicker = false;
                    ShowSkillTreeFeedback((def != null ? def.Name : "Beceri") + " -> SLOT " + (s + 1) + " ATANDI");
                }
            }

            if (MenuButton("ŞİMDİLİK GEÇ", new Rect(mr.x + mw * 0.5f - 105f * scale, mr.y + 162f * scale, 210f * scale, 42f * scale), false, scale))
                showSlotPicker = false;
        }

        // Skill Reset confirmation modal
        if (showResetConfirm)
        {
            float mw = 480f * scale;
            float mh = 220f * scale;
            Rect mr = new Rect((Screen.width - mw) * 0.5f, (Screen.height - mh) * 0.5f, mw, mh);
            GUI.DrawTexture(mr, darkTexture);
            DrawCard(mr);
            GUI.Label(new Rect(mr.x + 20f * scale, mr.y + 18f * scale, mw - 40f * scale, 32f * scale),
                "BECERİLERİ SIFIRLA", headingStyle);
            GUI.Label(new Rect(mr.x + 20f * scale, mr.y + 56f * scale, mw - 40f * scale, 64f * scale),
                "Tüm beceriler kapatılır, slotlar temizlenir ve harcanan " + AOTSkillSystem.GetTotalSpentSkillPoints() +
                " SP geri verilir.\nLevel ve XP sıfırlanmaz. Ücret: " + AOTSkillSystem.SkillResetCost + " CR", bodyStyle);

            if (MenuButton("ONAYLA", new Rect(mr.x + 28f * scale, mr.y + 150f * scale, 190f * scale, 44f * scale), true, scale, canReset))
            {
                if (AOTSkillSystem.TryResetSkills())
                    ShowSkillTreeFeedback("BECERİLER SIFIRLANDI • TÜM SP İADE EDİLDİ");
                else
                    ShowSkillTreeFeedback("SIFIRLAMA BAŞARISIZ");
                showResetConfirm = false;
            }
            if (MenuButton("İPTAL", new Rect(mr.x + mw - 218f * scale, mr.y + 150f * scale, 190f * scale, 44f * scale), false, scale))
                showResetConfirm = false;
        }
    }

    void DrawSelectedSkillBottomBar(Rect rect, float scale, bool interactive)
    {
        AOTSkillDefinition def = AOTSkillSystem.GetDefinition(hoveredSkillId ?? selectedSkillId);
        if (def == null) return;

        bool unlocked = AOTSkillSystem.IsUnlocked(def.Id);
        bool prereqMet = AOTSkillSystem.ArePrerequisitesMet(def.Id);
        bool canBuy = AOTSkillSystem.CanUnlock(def.Id);

        float pad = 16f * scale;
        float btnW = Mathf.Clamp(rect.width * 0.28f, 175f * scale, 240f * scale);
        float textW = rect.width - btnW - pad * 3f;

        string header = def.Name + "   (" + def.Cost + " SP)";
        if (def.Branch == AOTSkillBranch.Active)
        {
            if (def.CooldownSeconds > 0f)
                header += "   •   Bekleme: " + Mathf.RoundToInt(def.CooldownSeconds) + " sn";
            if (def.DurationSeconds > 0f)
                header += "   •   Süre: " + Mathf.RoundToInt(def.DurationSeconds) + " sn";
        }

        GUI.Label(new Rect(rect.x + pad, rect.y + 10f * scale, textW, 26f * scale), header, headingStyle);
        GUI.Label(new Rect(rect.x + pad, rect.y + 38f * scale, textW, 44f * scale), def.Description, bodyStyle);

        Rect btnRect = new Rect(rect.xMax - pad - btnW, rect.center.y - 22f * scale, btnW, 44f * scale);
        if (unlocked)
        {
            if (def.Branch == AOTSkillBranch.Active)
            {
                int slot = AOTSkillSystem.FindSlotForSkill(def.Id);
                string slotBtn = slot >= 0 ? "SLOT " + (slot + 1) + " • DEĞİŞTİR" : "SLOTA ATA (1–5)";
                if (MenuButton(slotBtn, btnRect, true, scale, interactive))
                {
                    slotPickerSkillId = def.Id;
                    showSlotPicker = true;
                }
            }
            else
            {
                MenuButton("AÇIK (PASSIVE)", btnRect, true, scale, false);
            }
        }
        else if (!prereqMet)
        {
            MenuButton("ÖN KOŞUL GEREKLİ", btnRect, false, scale, false);
        }
        else if (canBuy)
        {
            if (MenuButton("BECERİYİ AÇ (" + def.Cost + " SP)", btnRect, true, scale, interactive))
            {
                if (AOTSkillSystem.TryUnlock(def.Id))
                {
                    ShowSkillTreeFeedback(def.Name + " AÇILDI!");
                    if (def.Branch == AOTSkillBranch.Active)
                    {
                        slotPickerSkillId = def.Id;
                        showSlotPicker = true;
                    }
                }
            }
        }
        else
        {
            MenuButton("YETERSİZ PUAN (" + def.Cost + " SP)", btnRect, false, scale, false);
        }
    }

    void DrawAOTRSkillNode(AOTSkillId id, Vector2 center, float size, bool isDiamond, float scale, bool interactive)
    {
        AOTSkillDefinition def = AOTSkillSystem.GetDefinition(id);
        if (def == null) return;

        bool unlocked = AOTSkillSystem.IsUnlocked(id);
        bool prereqMet = AOTSkillSystem.ArePrerequisitesMet(id);
        bool canBuy = AOTSkillSystem.CanUnlock(id);
        bool isSelected = selectedSkillId == id;

        Rect nodeRect = new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size);
        bool hovered = interactive && nodeRect.Contains(Event.current.mousePosition);
        if (hovered)
            hoveredSkillId = id;

        // Selection / hover outer halo
        if (isSelected || hovered)
        {
            float halo = size * 1.16f;
            Rect haloRect = new Rect(center.x - halo * 0.5f, center.y - halo * 0.5f, halo, halo);
            GUI.color = isSelected ? new Color(1f, 0.86f, 0.45f, 0.90f) : new Color(0.95f, 0.82f, 0.50f, 0.45f);
            GUI.DrawTexture(haloRect, isDiamond ? nodeDiamondRingTex : nodeCircleRingTex);
        }

        // Inner dark disc / diamond fill
        GUI.color = unlocked
            ? new Color(0.20f, 0.14f, 0.06f, 0.98f)
            : (canBuy ? new Color(0.08f, 0.16f, 0.11f, 0.98f) : new Color(0.06f, 0.065f, 0.075f, 0.96f));
        GUI.DrawTexture(nodeRect, isDiamond ? nodeDiamondFillTex : nodeCircleFillTex);

        // Crisp double border ring (gold if unlocked, emerald-gold if ready, dim slate if locked)
        GUI.color = unlocked
            ? new Color(0.92f, 0.76f, 0.36f, 1f)
            : (canBuy ? new Color(0.45f, 0.88f, 0.56f, 0.95f) : (prereqMet ? new Color(0.68f, 0.56f, 0.34f, 0.65f) : new Color(0.32f, 0.34f, 0.38f, 0.65f)));
        GUI.DrawTexture(nodeRect, isDiamond ? nodeDiamondRingTex : nodeCircleRingTex);
        GUI.color = Color.white;

        // Node short glyph/label centered inside the shape
        GUIStyle nodeText = new GUIStyle(bodyStyle)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = Mathf.Max(9, Mathf.RoundToInt(11f * scale)),
            wordWrap = true
        };
        nodeText.normal.textColor = unlocked
            ? new Color(0.98f, 0.88f, 0.62f)
            : (canBuy ? new Color(0.75f, 0.96f, 0.80f) : new Color(0.70f, 0.72f, 0.75f));
        GUI.Label(new Rect(nodeRect.x + size * 0.14f, nodeRect.y + size * 0.18f, size * 0.72f, size * 0.64f),
            def.ShortLabel, nodeText);

        // Compact status badge just below node
        GUIStyle badgeStyle = new GUIStyle(mutedStyle)
        {
            alignment = TextAnchor.MiddleCenter,
            fontStyle = FontStyle.Bold,
            fontSize = Mathf.Max(9, Mathf.RoundToInt(10.5f * scale))
        };
        string badge;
        if (unlocked)
        {
            int slot = def.Branch == AOTSkillBranch.Active ? AOTSkillSystem.FindSlotForSkill(id) : -1;
            badge = slot >= 0 ? "AÇIK • [" + (slot + 1) + "]" : "AÇIK";
            badgeStyle.normal.textColor = new Color(0.92f, 0.76f, 0.38f);
        }
        else if (canBuy)
        {
            badge = def.Cost + " SP";
            badgeStyle.normal.textColor = new Color(0.46f, 0.90f, 0.58f);
        }
        else
        {
            badge = prereqMet ? def.Cost + " SP" : "KİLİTLİ";
            badgeStyle.normal.textColor = new Color(0.55f, 0.58f, 0.62f);
        }
        GUI.Label(new Rect(center.x - 68f * scale, nodeRect.yMax + 4f * scale, 136f * scale, 20f * scale), badge, badgeStyle);

        // Invisible clickable button over the node
        if (interactive && GUI.Button(nodeRect, GUIContent.none, GUIStyle.none))
        {
            selectedSkillId = id;
            if (unlocked && def.Branch == AOTSkillBranch.Active)
            {
                slotPickerSkillId = id;
                showSlotPicker = true;
            }
        }
    }

    void DrawSelectedSkillInspector(Rect rect, float scale, bool interactive)
    {
        AOTSkillDefinition def = AOTSkillSystem.GetDefinition(selectedSkillId);
        if (def == null) return;

        float pad = 18f * scale;
        float innerW = rect.width - pad * 2f;
        float y = rect.y + pad;

        bool unlocked = AOTSkillSystem.IsUnlocked(def.Id);
        bool prereqMet = AOTSkillSystem.ArePrerequisitesMet(def.Id);
        bool canBuy = AOTSkillSystem.CanUnlock(def.Id);

        string branchText = def.Branch == AOTSkillBranch.Passive ? "PASSIVE SKILL" : "ACTIVE SKILL";
        GUI.Label(new Rect(rect.x + pad, y, innerW, 22f * scale), branchText, mutedStyle);
        y += 24f * scale;

        GUI.Label(new Rect(rect.x + pad, y, innerW, 46f * scale), def.Name, headingStyle);
        y += 50f * scale;

        // Divider
        GUI.color = new Color(0.82f, 0.68f, 0.34f, 0.45f);
        GUI.DrawTexture(new Rect(rect.x + pad, y, innerW, 1.5f), Texture2D.whiteTexture);
        GUI.color = Color.white;
        y += 14f * scale;

        GUI.Label(new Rect(rect.x + pad, y, innerW, 92f * scale), def.Description, bodyStyle);
        y += 102f * scale;

        GUI.Label(new Rect(rect.x + pad, y, innerW, 24f * scale), "MALİYET  /  " + def.Cost + " SKILL POINT", mutedStyle);
        y += 24f * scale;

        if (def.Branch == AOTSkillBranch.Active && def.CooldownSeconds > 0f)
        {
            GUI.Label(new Rect(rect.x + pad, y, innerW, 24f * scale), "BEKLEME  /  " + Mathf.RoundToInt(def.CooldownSeconds) + " sn", mutedStyle);
            y += 24f * scale;
        }
        if (def.Branch == AOTSkillBranch.Active && def.DurationSeconds > 0f)
        {
            GUI.Label(new Rect(rect.x + pad, y, innerW, 24f * scale), "SÜRE  /  " + Mathf.RoundToInt(def.DurationSeconds) + " sn", mutedStyle);
            y += 24f * scale;
        }

        if (def.Prerequisites != null && def.Prerequisites.Length > 0)
        {
            y += 6f * scale;
            string reqNames = "";
            for (int i = 0; i < def.Prerequisites.Length; i++)
            {
                AOTSkillDefinition pre = AOTSkillSystem.GetDefinition(def.Prerequisites[i]);
                if (pre == null) continue;
                if (reqNames.Length > 0) reqNames += ", ";
                reqNames += pre.Name;
            }
            GUI.Label(new Rect(rect.x + pad, y, innerW, 48f * scale), "ÖN KOŞUL:\n" + reqNames, mutedStyle);
        }

        // Action button pinned at bottom of inspector panel
        Rect btnRect = new Rect(rect.x + pad, rect.yMax - pad - 44f * scale, innerW, 44f * scale);
        if (unlocked)
        {
            if (def.Branch == AOTSkillBranch.Active)
            {
                int slot = AOTSkillSystem.FindSlotForSkill(def.Id);
                string slotBtn = slot >= 0 ? "SLOT " + (slot + 1) + "  •  DEĞİŞTİR" : "SLOTA ATA (1–5)";
                if (MenuButton(slotBtn, btnRect, true, scale, interactive))
                {
                    slotPickerSkillId = def.Id;
                    showSlotPicker = true;
                }
            }
            else
            {
                MenuButton("AÇIK (PASSIVE)", btnRect, true, scale, false);
            }
        }
        else if (!prereqMet)
        {
            MenuButton("ÖN KOŞUL GEREKLİ", btnRect, false, scale, false);
        }
        else if (canBuy)
        {
            if (MenuButton("BECERİYİ AÇ  (" + def.Cost + " SP)", btnRect, true, scale, interactive))
            {
                if (AOTSkillSystem.TryUnlock(def.Id))
                {
                    ShowSkillTreeFeedback(def.Name + " AÇILDI!");
                    if (def.Branch == AOTSkillBranch.Active)
                    {
                        slotPickerSkillId = def.Id;
                        showSlotPicker = true;
                    }
                }
            }
        }
        else
        {
            MenuButton("YETERSİZ PUAN  (" + def.Cost + " SP)", btnRect, false, scale, false);
        }
    }

    static void DrawStraightVerticalLine(float x, float yStart, float yEnd, bool unlocked, float scale)
    {
        float top = Mathf.Min(yStart, yEnd);
        float height = Mathf.Abs(yEnd - yStart);
        if (height < 1f) return;

        float thickness = Mathf.Max(2f, 2.8f * scale);
        Color prevColor = GUI.color;
        GUI.color = unlocked
            ? new Color(0.90f, 0.74f, 0.36f, 0.96f)
            : new Color(0.55f, 0.46f, 0.28f, 0.45f);
        GUI.DrawTexture(new Rect(x - thickness * 0.5f, top, thickness, height), Texture2D.whiteTexture);
        GUI.color = prevColor;
    }

    static void DrawDiagonalLine(Vector2 a, Vector2 b, bool unlocked, float scale)
    {
        Vector2 delta = b - a;
        float length = delta.magnitude;
        if (length < 1f) return;

        float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        float thickness = Mathf.Max(1.8f, 2.6f * scale);

        Matrix4x4 prevMatrix = GUI.matrix;
        Color prevColor = GUI.color;
        GUI.color = unlocked
            ? new Color(0.90f, 0.74f, 0.36f, 0.96f)
            : new Color(0.55f, 0.46f, 0.28f, 0.42f);

        GUIUtility.RotateAroundPivot(angle, a);
        GUI.DrawTexture(new Rect(a.x, a.y - thickness * 0.5f, length, thickness), Texture2D.whiteTexture);

        GUI.matrix = prevMatrix;
        GUI.color = prevColor;
    }

    void ShowSkillTreeFeedback(string message)
    {
        skillTreeFeedback = message;
        skillTreeFeedbackUntil = Time.unscaledTime + 2.6f;
    }

    enum SettingsTab { General, Graphics, Controls }
    SettingsTab settingsTab = SettingsTab.General;

    void DrawSettings(float scale)
    {
        float x = Screen.width * 0.17f;
        float topY = Screen.height * 0.31f;
        float panelW = Screen.width * 0.66f;
        float tabW = 190f * scale;
        float tabH = 40f * scale;
        float tabGap = 12f * scale;

        GUI.Label(new Rect(x, topY - 40f * scale, 400f * scale, 34f * scale), "SETTINGS", headingStyle);

        // Top tab bar: GENERAL | GRAPHICS | CONTROLS
        if (MenuButton("GENERAL", new Rect(x, topY, tabW, tabH), settingsTab == SettingsTab.General, scale))
        {
            settingsTab = SettingsTab.General;
            waitingForKey = false;
        }
        if (MenuButton("GRAPHICS", new Rect(x + tabW + tabGap, topY, tabW, tabH), settingsTab == SettingsTab.Graphics, scale))
        {
            settingsTab = SettingsTab.Graphics;
            waitingForKey = false;
        }
        if (MenuButton("CONTROLS", new Rect(x + (tabW + tabGap) * 2f, topY, tabW, tabH), settingsTab == SettingsTab.Controls, scale))
        {
            settingsTab = SettingsTab.Controls;
        }

        float cardY = topY + 56f * scale;
        float cardH = 380f * scale;
        DrawCard(new Rect(x, cardY, panelW, cardH));

        float innerX = x + 36f * scale;
        float innerY = cardY + 34f * scale;

        if (settingsTab == SettingsTab.General)
        {
            DrawSlider("MASTER VOLUME", "AOT_MasterVolume", innerX, innerY, scale);
            DrawSlider("MUSIC VOLUME", "AOT_MusicVolume", innerX, innerY + 62f * scale, scale);
            DrawSlider("EFFECTS VOLUME", "AOT_EffectsVolume", innerX, innerY + 124f * scale, scale);

            float sensitivity = PlayerPrefs.GetFloat("TitanMouseSensitivity", 2f);
            GUI.Label(new Rect(innerX, innerY + 196f * scale, 180f * scale, 30f * scale), "LOOK SENSITIVITY", bodyStyle);
            float changedSensitivity = GUI.HorizontalSlider(
                new Rect(innerX + 190f * scale, innerY + 206f * scale, 300f * scale, 22f * scale),
                sensitivity, 0.2f, 10f);
            if (!Mathf.Approximately(changedSensitivity, sensitivity))
            {
                PlayerPrefs.SetFloat("TitanMouseSensitivity", changedSensitivity);
                PlayerPrefs.Save();
                if (player != null) player.mouseSensitivity = changedSensitivity;
            }
            GUI.Label(new Rect(innerX + 510f * scale, innerY + 196f * scale, 90f * scale, 30f * scale), changedSensitivity.ToString("0.0"), bodyStyle);

            if (AOTSkillSystem.HasAutoNapeLock)
            {
                bool autoNapeEnabled = AOTSkillSystem.IsAutoNapeLockEnabled;
                if (MenuButton("AUTO NAPE LOCK  /  " + (autoNapeEnabled ? "ON" : "OFF"),
                    new Rect(innerX, innerY + 260f * scale, 320f * scale, 42f * scale), autoNapeEnabled, scale))
                {
                    AOTSkillSystem.IsAutoNapeLockEnabled = !autoNapeEnabled;
                }
            }
        }
        else if (settingsTab == SettingsTab.Graphics)
        {
            GUI.Label(new Rect(innerX, innerY, 200f * scale, 30f * scale), "RENDER DISTANCE", bodyStyle);
            int changedLevel = Mathf.RoundToInt(GUI.HorizontalSlider(
                new Rect(innerX + 190f * scale, innerY + 10f * scale, 300f * scale, 22f * scale),
                RenderDistanceLevel, 1f, RenderDistancePresets.Length));
            if (changedLevel != RenderDistanceLevel)
                RenderDistanceLevel = changedLevel;
            GUI.Label(new Rect(innerX + 510f * scale, innerY, 150f * scale, 30f * scale),
                RenderDistanceLevel + "  (" + Mathf.RoundToInt(CurrentRenderDistanceMeters) + "m)", bodyStyle);

            float btnW = 315f * scale;
            float btnH = 40f * scale;
            float colGap = 335f * scale;
            float rowGap = 50f * scale;
            float row0Y = innerY + 52f * scale;

            if (MenuButton("DISPLAY  /  " + (fullscreen ? "FULLSCREEN" : "WINDOWED"),
                new Rect(innerX, row0Y, btnW, btnH), false, scale))
            {
                fullscreen = !fullscreen;
                Screen.fullScreen = fullscreen;
                PlayerPrefs.SetInt("AOT_Fullscreen", fullscreen ? 1 : 0);
                PlayerPrefs.Save();
            }
            if (MenuButton("RESOLUTION  /  " + Screen.width + " × " + Screen.height,
                new Rect(innerX + colGap, row0Y, btnW, btnH), false, scale))
            {
                Resolution[] resolutions = Screen.resolutions;
                if (resolutions.Length > 0)
                {
                    resolutionIndex = (resolutionIndex + 1) % resolutions.Length;
                    Resolution next = resolutions[resolutionIndex];
                    Screen.SetResolution(next.width, next.height, Screen.fullScreen);
                    PlayerPrefs.SetInt("AOT_ResolutionWidth", next.width);
                    PlayerPrefs.SetInt("AOT_ResolutionHeight", next.height);
                    PlayerPrefs.Save();
                }
            }

            if (MenuButton("PARÇACIK / BUHAR  /  " + ParticleQualityLabels[ParticleQualityLevel],
                new Rect(innerX, row0Y + rowGap, btnW, btnH), IsLowParticles, scale))
            {
                ParticleQualityLevel = (ParticleQualityLevel + 1) % ParticleQualityLabels.Length;
            }
            if (MenuButton("GÖLGE KALİTESİ  /  " + ShadowQualityLabels[ShadowQualityLevel],
                new Rect(innerX + colGap, row0Y + rowGap, btnW, btnH), ShadowQualityLevel == 0, scale))
            {
                ShadowQualityLevel = (ShadowQualityLevel + 1) % ShadowQualityLabels.Length;
            }

            if (MenuButton("MSAA  /  " + MsaaLevelLabels[MsaaLevel],
                new Rect(innerX, row0Y + rowGap * 2f, btnW, btnH), MsaaLevel == 0, scale))
            {
                MsaaLevel = (MsaaLevel + 1) % MsaaSamplePresets.Length;
            }
            if (MenuButton("DOKU KALİTESİ  /  " + TextureQualityLabels[TextureQualityLevel],
                new Rect(innerX + colGap, row0Y + rowGap * 2f, btnW, btnH), TextureQualityLevel < 2, scale))
            {
                TextureQualityLevel = (TextureQualityLevel + 1) % TextureQualityLabels.Length;
            }

            if (MenuButton("ÇÖZÜNÜRLÜK ÖLÇEĞİ  /  %" + Mathf.RoundToInt(CurrentRenderScale * 100f),
                new Rect(innerX, row0Y + rowGap * 3f, btnW, btnH), RenderScaleLevel < 3, scale))
            {
                RenderScaleLevel = (RenderScaleLevel + 1) % RenderScalePresets.Length;
            }
            if (MenuButton("PERFORMANCE MODE  /  " + (performanceMode ? "ON" : "OFF"),
                new Rect(innerX + colGap, row0Y + rowGap * 3f, btnW, btnH), performanceMode, scale))
            {
                performanceMode = !performanceMode;
                PlayerPrefs.SetInt(PerformanceModePrefKey, performanceMode ? 1 : 0);
                PlayerPrefs.Save();
                ApplyPerformanceMode(performanceMode);
                ApplyGraphicsSettings();
            }
        }
        else if (settingsTab == SettingsTab.Controls)
        {
            string hint = waitingForKey ? "PRESS ANY KEY...  (ESC TO CANCEL)" : "CLICK A BINDING TO CHANGE KEY";
            GUI.Label(new Rect(innerX, innerY - 6f * scale, 600f * scale, 30f * scale), hint, bodyStyle);

            float colGap = 340f * scale;
            float rowGap = 50f * scale;
            float bindW = 310f * scale;
            float bindH = 40f * scale;
            for (int i = 0; i < RebindActions.Length; i++)
            {
                int column = i % 2;
                int row = i / 2;
                Rect rect = new Rect(innerX + column * colGap, innerY + 34f * scale + row * rowGap, bindW, bindH);
                bool activeBind = waitingForKey && waitingAction == RebindActions[i];
                string label = activeBind
                    ? RebindLabels[i] + "  /  PRESS KEY"
                    : RebindLabels[i] + "  /  " + TitanKeybinds.Get(RebindActions[i]);
                if (MenuButton(label, rect, activeBind, scale))
                {
                    waitingForKey = true;
                    waitingAction = RebindActions[i];
                    rebindArmedFrame = Time.frameCount;
                }
            }
        }

        if (MenuButton("BACK", new Rect(x, cardY + cardH + 22f * scale, 180f * scale, 44f * scale), false, scale))
        {
            waitingForKey = false;
            page = Page.Main;
        }
    }

    void CapturePerformanceBaseline(bool force)
    {
        if (hasPerformanceBaseline && !force)
            return;

        baseShadows = QualitySettings.shadows;
        baseShadowDistance = QualitySettings.shadowDistance;
        baseShadowResolution = QualitySettings.shadowResolution;
        baseShadowCascades = QualitySettings.shadowCascades;
        baseLodBias = QualitySettings.lodBias;
        baseTextureMipLimit = QualitySettings.globalTextureMipmapLimit;
        basePixelLightCount = QualitySettings.pixelLightCount;
        baseAnisotropicFiltering = QualitySettings.anisotropicFiltering;
        baseSoftParticles = QualitySettings.softParticles;
        baseParticleRaycastBudget = QualitySettings.particleRaycastBudget;
        baseAntiAliasing = QualitySettings.antiAliasing;

        UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        cachedBaselineUrpAsset = urp;
        if (urp != null)
        {
            baseUrpShadowDistance = urp.shadowDistance;
            baseUrpRenderScale = urp.renderScale;
            baseUrpMsaaSampleCount = urp.msaaSampleCount;
            baseUrpSupportsOpaque = urp.supportsCameraOpaqueTexture;
            baseUrpSupportsDepth = urp.supportsCameraDepthTexture;
        }

        hasPerformanceBaseline = true;
    }

    void ApplyPerformanceMode(bool enabled)
    {
        if (!hasPerformanceBaseline)
            CapturePerformanceBaseline(false);

        if (enabled && performanceModeApplied)
        {
            ApplyCameraPerformanceSettings(Camera.main, true);
            return;
        }
        if (!enabled && !performanceModeApplied)
            return;

        UniversalRenderPipelineAsset urp = cachedBaselineUrpAsset != null
            ? cachedBaselineUrpAsset
            : GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;

        if (enabled)
        {
            // Balanced low-spec optimizations (helps integrated GPUs, ~2GB VRAM, ~3.4GB RAM, and 2c/4t CPUs).
            QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
            QualitySettings.shadowDistance = Mathf.Min(baseShadowDistance, 30f);
            QualitySettings.shadowCascades = 1;
            QualitySettings.lodBias = Mathf.Min(baseLodBias, 0.7f);
            QualitySettings.globalTextureMipmapLimit = Mathf.Max(baseTextureMipLimit, 1);
            QualitySettings.pixelLightCount = Mathf.Min(basePixelLightCount, 1);
            QualitySettings.anisotropicFiltering = AnisotropicFiltering.Disable;
            QualitySettings.softParticles = false;
            QualitySettings.particleRaycastBudget = Mathf.Min(baseParticleRaycastBudget, 32);
            QualitySettings.antiAliasing = 0;

            if (urp != null)
            {
                urp.shadowDistance = Mathf.Min(baseUrpShadowDistance, 30f);
                urp.renderScale = Mathf.Min(baseUrpRenderScale, 0.8f);
                urp.msaaSampleCount = 1;
                // Keep opaque/depth textures available: the canal water shader samples both.
            }

            ApplyCameraPerformanceSettings(Camera.main, true);
            performanceModeApplied = true;
        }
        else
        {
            QualitySettings.shadows = baseShadows;
            QualitySettings.shadowResolution = baseShadowResolution;
            QualitySettings.shadowDistance = baseShadowDistance;
            QualitySettings.shadowCascades = baseShadowCascades;
            QualitySettings.lodBias = baseLodBias;
            QualitySettings.globalTextureMipmapLimit = baseTextureMipLimit;
            QualitySettings.pixelLightCount = basePixelLightCount;
            QualitySettings.anisotropicFiltering = baseAnisotropicFiltering;
            QualitySettings.softParticles = baseSoftParticles;
            QualitySettings.particleRaycastBudget = baseParticleRaycastBudget;
            QualitySettings.antiAliasing = baseAntiAliasing;

            if (urp != null)
            {
                urp.shadowDistance = baseUrpShadowDistance;
                urp.renderScale = baseUrpRenderScale;
                urp.msaaSampleCount = baseUrpMsaaSampleCount;
                urp.supportsCameraOpaqueTexture = baseUrpSupportsOpaque;
                urp.supportsCameraDepthTexture = baseUrpSupportsDepth;
            }

            ApplyCameraPerformanceSettings(cachedBaselineCamera != null ? cachedBaselineCamera : Camera.main, false);
            performanceModeApplied = false;
        }
    }

    void ApplyGraphicsSettings()
    {
        UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        float dist = CurrentRenderDistanceMeters;
        float baseShadowDist = Mathf.Clamp(dist * 0.45f, 15f, 150f);

        // Particles / Steam
        bool lowParticles = IsLowParticles || performanceMode;
        QualitySettings.softParticles = !lowParticles;
        QualitySettings.particleRaycastBudget = lowParticles ? 16 : 64;

        // Texture quality (globalTextureMipmapLimit: 0=Full, 1=Half, 2=Quarter)
        int mipLimit = TextureQualityLevel == 0 ? 2 : (TextureQualityLevel == 1 ? 1 : 0);
        if (performanceMode && mipLimit < 1) mipLimit = 1;
        QualitySettings.globalTextureMipmapLimit = mipLimit;

        // Shadow quality (0=Off, 1=Low, 2=Medium, 3=High)
        int sLevel = performanceMode ? Mathf.Min(ShadowQualityLevel, 1) : ShadowQualityLevel;
        float shadowDist = 0f;
        if (sLevel == 0)
        {
            QualitySettings.shadows = UnityEngine.ShadowQuality.Disable;
            shadowDist = 0f;
        }
        else if (sLevel == 1)
        {
            QualitySettings.shadows = UnityEngine.ShadowQuality.HardOnly;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Low;
            QualitySettings.shadowCascades = 1;
            shadowDist = Mathf.Min(baseShadowDist, 35f);
        }
        else if (sLevel == 2)
        {
            QualitySettings.shadows = UnityEngine.ShadowQuality.All;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.Medium;
            QualitySettings.shadowCascades = 2;
            shadowDist = Mathf.Min(baseShadowDist, 85f);
        }
        else
        {
            QualitySettings.shadows = UnityEngine.ShadowQuality.All;
            QualitySettings.shadowResolution = UnityEngine.ShadowResolution.High;
            QualitySettings.shadowCascades = 4;
            shadowDist = baseShadowDist;
        }
        QualitySettings.shadowDistance = shadowDist;

        // MSAA (1x / 2x / 4x)
        int msaaSamples = performanceMode ? 1 : MsaaSamplePresets[MsaaLevel];
        QualitySettings.antiAliasing = msaaSamples > 1 ? msaaSamples : 0;

        // URP Render Scale & pipeline settings
        float renderScale = performanceMode ? Mathf.Min(CurrentRenderScale, 0.8f) : CurrentRenderScale;
        if (urp != null)
        {
            urp.shadowDistance = shadowDist;
            urp.msaaSampleCount = msaaSamples;
            urp.renderScale = renderScale;
        }

        // Apply camera MSAA flag safely without steady-state allocation
        int camCount = FillAllCameras();
        for (int i = 0; i < camCount; i++)
        {
            if (cachedAllCameras[i] != null)
                cachedAllCameras[i].allowMSAA = msaaSamples > 1;
        }

        ApplyRenderDistance();
    }

    Camera[] cachedAllCameras = new Camera[8];

    int FillAllCameras()
    {
        int needed = Camera.allCamerasCount;
        if (needed > cachedAllCameras.Length)
            cachedAllCameras = new Camera[Mathf.NextPowerOfTwo(needed)];
        return Camera.GetAllCameras(cachedAllCameras);
    }

    void ApplyRenderDistance()
    {
        float dist = CurrentRenderDistanceMeters;

        // Apply to every active camera safely without steady-state GC allocation
        int camCount = FillAllCameras();
        for (int i = 0; i < camCount; i++)
        {
            if (cachedAllCameras[i] != null)
                cachedAllCameras[i].farClipPlane = dist;
        }
        if (Camera.main != null)
            Camera.main.farClipPlane = dist;

        // Smooth linear fog matching the clip plane so culling looks natural and hides hard pop-in
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = dist * 0.45f;
        RenderSettings.fogEndDistance = dist * 0.96f;

        // Scale shadows (respecting ShadowQualityLevel), LOD, and terrain details with render distance
        int sLevel = performanceMode ? Mathf.Min(ShadowQualityLevel, 1) : ShadowQualityLevel;
        float baseShadowDist = Mathf.Clamp(dist * 0.45f, 15f, 150f);
        float shadowDist = sLevel == 0 ? 0f : (sLevel == 1 ? Mathf.Min(baseShadowDist, 35f) : (sLevel == 2 ? Mathf.Min(baseShadowDist, 85f) : baseShadowDist));
        QualitySettings.shadowDistance = shadowDist;
        float t = Mathf.InverseLerp(RenderDistancePresets[0], RenderDistancePresets[RenderDistancePresets.Length - 1], dist);
        QualitySettings.lodBias = Mathf.Lerp(0.45f, 1.4f, t);

        UniversalRenderPipelineAsset urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp != null)
            urp.shadowDistance = shadowDist;

        Terrain terrain = Terrain.activeTerrain;
        if (terrain != null)
        {
            terrain.detailObjectDistance = Mathf.Clamp(dist * 0.5f, 10f, 200f);
            terrain.treeDistance = Mathf.Clamp(dist * 0.9f, 40f, 600f);
        }
    }

    void ApplyCameraPerformanceSettings(Camera cam, bool enabled)
    {
        if (cam == null)
            return;

        if (enabled)
        {
            if (cachedBaselineCamera != cam)
            {
                cachedBaselineCamera = cam;
                baseCameraFarClip = cam.farClipPlane;
                baseCameraAllowMsaa = cam.allowMSAA;
                baseCameraAllowHdr = cam.allowHDR;
            }
            cam.farClipPlane = CurrentRenderDistanceMeters;
            cam.allowMSAA = false;
            cam.allowHDR = false;
        }
        else if (cachedBaselineCamera == cam)
        {
            cam.farClipPlane = CurrentRenderDistanceMeters;
            cam.allowMSAA = baseCameraAllowMsaa;
            cam.allowHDR = baseCameraAllowHdr;
            cachedBaselineCamera = null;
        }
    }

    void DrawStats(float scale)
    {
        float x = Screen.width * 0.23f; float y = Screen.height * 0.29f;
        GUI.Label(new Rect(x, y - 48f * scale, 600f * scale, 40f * scale), "SCOUT RECORD", headingStyle);
        DrawCard(new Rect(x, y, Screen.width * 0.56f, Screen.height * 0.44f));
        string[] labels = { "TITANS KILLED", "MISSIONS COMPLETED", "MISSIONS FAILED", "TIME IN FIELD", "OVERALL GEAR" };
        string[] values = {
            PlayerPrefs.GetInt("AOT_TotalTitanKills").ToString(),
            PlayerPrefs.GetInt("AOT_MissionsCompleted").ToString(),
            PlayerPrefs.GetInt("AOT_MissionsFailed").ToString(),
            FormatTime(PlayerPrefs.GetFloat("AOT_TotalPlaySeconds")), AOTProgression.OverallGradeName
        };
        for (int i = 0; i < labels.Length; i++)
        {
            GUI.Label(new Rect(x + 32f * scale, y + (25f + i * 55f) * scale, 340f * scale, 35f * scale), labels[i], bodyStyle);
            GUI.Label(new Rect(x + Screen.width * 0.38f, y + (25f + i * 55f) * scale, 220f * scale, 35f * scale), values[i], headingStyle);
        }
        if (MenuButton("BACK", new Rect(x + 32f * scale, y + 345f * scale, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
    }

    void DrawProfile(float scale)
    {
        float x = Screen.width * 0.22f; float y = Screen.height * 0.3f;
        GUI.Label(new Rect(x, y - 48f * scale, 700f * scale, 42f * scale), "SCOUT PROFILE", headingStyle);
        DrawCard(new Rect(x, y, Screen.width * 0.58f, Screen.height * 0.4f));
        // Keep the long identity line from wrapping and clipping inside the profile card.
        AOTCloudProfileService online = AOTCloudProfileService.Instance;
        GUI.Label(new Rect(x + 35f * scale, y + 28f * scale, 650f * scale, 48f * scale),
            online != null && online.IsReady && !string.IsNullOrEmpty(online.Nickname) ? online.Nickname : "EREN YEAGER", titleStyle);
        GUI.Label(new Rect(x + 35f * scale, y + 75f * scale, 600f * scale, 30f * scale), "SCOUT REGIMENT", headingStyle);
        GUI.Label(new Rect(x + 35f * scale, y + 119f * scale, 600f * scale, 36f * scale),
            "LEVEL  /  " + AOTSkillSystem.Level + "   (" + AOTSkillSystem.CurrentXp + "/" + AOTSkillSystem.XpRequiredForNextLevel + " XP)   •   SP: " + AOTSkillSystem.SkillPoints, headingStyle);
        GUI.Label(new Rect(x + 35f * scale, y + 165f * scale, 600f * scale, 36f * scale),
            "GEAR CLASS  /  " + AOTProgression.OverallGradeName + "   •   CREDITS  /  " + AOTProgression.Currency, bodyStyle);
        GUI.Label(new Rect(x + 35f * scale, y + 211f * scale, 650f * scale, 60f * scale),
            "The four equipment attributes share one grade ladder. Overall rank follows the lowest attribute.", mutedStyle);
        if (MenuButton("BACK", new Rect(x + 35f * scale, y + 320f * scale, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
    }

    void DrawResults(float scale)
    {
        AOTMissionResultSnapshot mpResults = AOTMultiplayer.IsConnected ? AOTProgression.LatestMultiplayerResults : null;
        bool displaySuccess = mpResults != null ? mpResults.success : missionSuccess;
        float displayElapsed = mpResults != null ? mpResults.elapsedSeconds : AOTProgression.MissionElapsed;
        int displayTeamKills = mpResults != null ? mpResults.teamKills : AOTProgression.MissionTitanKills;
        int displayTarget = mpResults != null ? mpResults.targetTitans : AOTProgression.MissionTitanTarget;
        int soloScore = AOTProgression.CalculateContributionScore(AOTProgression.MissionPersonalTitanKills, 0);
        int displayTeamScore = mpResults != null ? mpResults.teamScore : soloScore;

        float cx = Screen.width * 0.5f; float y = Screen.height * 0.11f;
        GUI.Label(new Rect(cx - 380f * scale, y, 760f * scale, 68f * scale),
            displaySuccess ? "GÖREV TAMAMLANDI" : "GÖREV BAŞARISIZ", displaySuccess ? titleStyle : headingStyle);
        GUI.Label(new Rect(cx - 330f * scale, y + 72f * scale, 660f * scale, 30f * scale),
            RankLabels[(int)AOTProgression.SelectedMission] + "  /  SHIGANSHINA BÖLGESİ", bodyStyle);

        int objXp = AOTOptionalObjectives.LastBonusXp;
        int objCr = AOTOptionalObjectives.LastBonusCredits;
        System.Collections.Generic.List<string> rows = new System.Collections.Generic.List<string>(6)
        {
            "TOPLAM SÜRE  /  " + FormatTime(displayElapsed),
            "TAKIM TİTAN ÖLDÜRME  /  " + displayTeamKills + " / " + displayTarget,
            "BİREYSEL ÖLDÜRME  /  " + AOTProgression.MissionPersonalTitanKills + " Titan",
            "KAZANILAN ÖDÜL  /  " + missionReward + " CREDITS  •  " + AOTSkillSystem.MissionXpEarned + " XP"
        };
        if (objXp > 0 || objCr > 0)
            rows.Add("YAN GÖREV BONUSU  /  +" + objCr + " CR  •  +" + objXp + " XP");
        if (AOTSkillSystem.MissionLevelUps > 0)
            rows.Add("SEVİYE ATLADIN  /  LEVEL UP! (+" + AOTSkillSystem.MissionLevelUps + " SP)");
        rows.Add("SEVİYE  /  LVL " + AOTSkillSystem.Level + "  (" + AOTSkillSystem.CurrentXp + "/" + AOTSkillSystem.XpRequiredForNextLevel + " XP)");

        float rowWidth = 760f * scale;
        float rowY = y + 114f * scale;
        for (int i = 0; i < rows.Count; i++)
        {
            float rowHeight = Mathf.Max(30f * scale, bodyStyle.CalcHeight(new GUIContent(rows[i]), rowWidth) + 8f * scale);
            GUI.Label(new Rect(cx - 340f * scale, rowY, rowWidth, rowHeight), rows[i], bodyStyle);
            rowY += rowHeight + 4f * scale;
        }

        if (AOTOptionalObjectives.HasActiveObjectives)
        {
            float objBoxX = Screen.width - 330f * scale;
            float objBoxY = y + 114f * scale;
            float objBoxW = 290f * scale;
            float objBoxH = (32f + AOTOptionalObjectives.ActiveObjectives.Count * 24f) * scale;
            DrawCard(new Rect(objBoxX, objBoxY, objBoxW, objBoxH));
            GUIStyle ohStyle = new GUIStyle(bodyStyle) { fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * scale)), fontStyle = FontStyle.Bold };
            ohStyle.normal.textColor = new Color(0.88f, 0.72f, 0.36f, 1f);
            GUI.Label(new Rect(objBoxX + 12f * scale, objBoxY + 6f * scale, objBoxW - 24f * scale, 20f * scale), "YAN GÖREVLER", ohStyle);
            int maxKills = GetBestPartyKills(displayTeamKills);
            for (int i = 0; i < AOTOptionalObjectives.ActiveObjectives.Count; i++)
            {
                AOTObjectiveId oid = AOTOptionalObjectives.ActiveObjectives[i];
                AOTObjectiveState st = AOTOptionalObjectives.GetState(oid, displayTeamKills, displayTarget, AOTProgression.MissionPersonalTitanKills, maxKills, AOTMultiplayer.IsConnected, true);
                string mark = st == AOTObjectiveState.Completed ? "[✓] " : "[✗] ";
                GUIStyle orStyle = new GUIStyle(bodyStyle) { fontSize = Mathf.Max(10, Mathf.RoundToInt(11f * scale)) };
                orStyle.normal.textColor = st == AOTObjectiveState.Completed ? new Color(0.35f, 0.90f, 0.52f, 1f) : new Color(0.92f, 0.36f, 0.34f, 1f);
                GUI.Label(new Rect(objBoxX + 12f * scale, objBoxY + (28f + i * 24f) * scale, objBoxW - 24f * scale, 22f * scale), mark + AOTOptionalObjectives.GetTitle(oid), orStyle);
            }
        }

        float tableY = Mathf.Max(y + 296f * scale, rowY + 12f * scale);
        GUI.Label(new Rect(cx - 340f * scale, tableY, 680f * scale, 28f * scale),
            "OYUNCU İSTATİSTİKLERİ  (ÖLDÜRME / KATKI PUANI)", headingStyle);
        tableY += 34f * scale;

        if (mpResults != null && mpResults.players.Count > 0)
        {
            for (int i = 0; i < mpResults.players.Count && i < 4; i++)
            {
                AOTMissionResultRow row = mpResults.players[i];
                string line = row.nickname + "   —   " + row.kills + " Titan   •   " + row.score + " Puan";
                GUI.Label(new Rect(cx - 340f * scale, tableY + i * 30f * scale, 680f * scale, 26f * scale), line, bodyStyle);
            }
            tableY += Mathf.Min(4, mpResults.players.Count) * 30f * scale + 16f * scale;
        }
        else
        {
            string soloLine = "Oyuncu   —   " + AOTProgression.MissionPersonalTitanKills + " Titan   •   " + soloScore + " Puan";
            GUI.Label(new Rect(cx - 340f * scale, tableY, 680f * scale, 26f * scale), soloLine, bodyStyle);
            tableY += 46f * scale;
        }

        bool isJoinClient = AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost;
        if (!isJoinClient)
        {
            if (MenuButton("ANA MENÜYE DÖN", new Rect(cx - 270f * scale, tableY, 250f * scale, 50f * scale), false, scale))
            {
                if (AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost)
                {
                    var manager = Unity.Netcode.NetworkManager.Singleton;
                    if (manager != null && manager.SceneManager != null)
                        manager.SceneManager.LoadScene("AOTMenu", LoadSceneMode.Single);
                }
                else
                {
                    Time.timeScale = 1f;
                    SceneManager.LoadScene("AOTMenu");
                }
            }
            if (MenuButton("YENİDEN OYNA", new Rect(cx + 20f * scale, tableY, 250f * scale, 50f * scale), true, scale))
            {
                if (AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost)
                {
                    AOTMultiplayer.StartSharedMission(AOTProgression.SelectedMission);
                }
                else
                {
                    Time.timeScale = 1f;
                    AOTProgression.BeginMission(AOTProgression.SelectedMission);
                    SceneManager.LoadScene("ShiganshinaDistrict");
                }
            }
        }
        else
        {
            GUI.Label(new Rect(cx - 320f * scale, tableY + 8f * scale, 640f * scale, 34f * scale),
                "Parti liderinin seçimi bekleniyor…", mutedStyle);
        }
    }

    void DrawCombatHUD(float scale)
    {
        if (player == null || odm == null) return;

        // AOTR-style minimal bottom bar cluster: CAN (gold-trimmed crimson crest bar),
        // GAZ (gold-trimmed deep indigo bar + %), KILIÇ (segmented blade bar + reloads).
        float clusterW = Mathf.Min(560f * scale, Screen.width * 0.72f);
        float cx = Screen.width * 0.5f;
        float topY = Screen.height - 96f * scale;

        Color goldTrim = new Color(0.82f, 0.70f, 0.36f, 0.96f);
        Color darkTrack = new Color(0.08f, 0.08f, 0.11f, 0.88f);

        // 1. CAN (top bar with subtle golden crest peak)
        float hpW = clusterW;
        float hpH = 16f * scale;
        float hpX = cx - hpW * 0.5f;
        float hpRatio = player.maxHealth > 0 ? Mathf.Clamp01((float)player.currentHealth / player.maxHealth) : 0f;
        DrawGoldOrnamentPeak(cx, topY - 1f * scale, scale, goldTrim);
        DrawGoldFramedBar(new Rect(hpX, topY, hpW, hpH), hpRatio,
            new Color(0.56f, 0.10f, 0.12f, 0.96f), new Color(0.76f, 0.18f, 0.18f, 0.55f),
            darkTrack, goldTrim, scale);

        // Tiny centered HP readout just above the bar corners
        GUIStyle smallHudStyle = new GUIStyle(bodyStyle)
        {
            fontSize = Mathf.Max(10, Mathf.RoundToInt(13f * scale)),
            alignment = TextAnchor.MiddleCenter
        };
        smallHudStyle.normal.textColor = new Color(0.92f, 0.90f, 0.84f, 0.92f);

        float subY = topY + hpH + 10f * scale;
        float subGap = 24f * scale;
        float subW = (clusterW - subGap) * 0.5f;
        float subH = 14f * scale;

        // 2. GAZ (bottom-left deep violet/indigo bar + percentage)
        float gasX = hpX;
        float gasRatio = odm.GasCapacity > 0f ? Mathf.Clamp01(odm.CurrentGas / odm.GasCapacity) : 0f;
        DrawGoldFramedBar(new Rect(gasX, subY, subW, subH), gasRatio,
            new Color(0.24f, 0.18f, 0.36f, 0.96f), new Color(0.42f, 0.32f, 0.58f, 0.55f),
            darkTrack, goldTrim, scale);
        smallHudStyle.alignment = TextAnchor.MiddleLeft;
        GUI.Label(new Rect(gasX + 2f * scale, subY + subH + 2f * scale, subW * 0.5f, 18f * scale),
            "GAZ", smallHudStyle);
        smallHudStyle.alignment = TextAnchor.MiddleRight;
        GUI.Label(new Rect(gasX + subW * 0.5f, subY + subH + 2f * scale, subW * 0.5f - 2f * scale, 18f * scale),
            Mathf.RoundToInt(gasRatio * 100f) + "%", smallHudStyle);

        // 3. KILIÇ (bottom-right segmented durability bar + reloads remaining)
        int maxDurability = Mathf.Max(1, AOTProgression.GetBladeDurability());
        int durability = AOTProgression.MissionActive ? AOTProgression.MissionBladeUsesRemaining : maxDurability;
        float bladeX = hpX + subW + subGap;
        DrawSegmentedBladeBar(new Rect(bladeX, subY, subW, subH), durability, maxDurability,
            new Color(0.58f, 0.21f, 0.20f, 0.96f), new Color(0.80f, 0.34f, 0.26f, 0.55f),
            darkTrack, goldTrim, scale);
        smallHudStyle.alignment = TextAnchor.MiddleLeft;
        GUI.Label(new Rect(bladeX + 2f * scale, subY + subH + 2f * scale, subW * 0.65f, 18f * scale),
            durability + "/" + maxDurability + "  •  R:" + AOTProgression.MissionReloadsRemaining, smallHudStyle);
        smallHudStyle.alignment = TextAnchor.MiddleRight;
        GUI.Label(new Rect(bladeX + subW * 0.65f, subY + subH + 2f * scale, subW * 0.35f - 2f * scale, 18f * scale),
            "KILIÇ", smallHudStyle);

        // Subtle CAN label tucked centered above the crest
        smallHudStyle.alignment = TextAnchor.MiddleCenter;
        smallHudStyle.normal.textColor = new Color(0.92f, 0.86f, 0.68f, 0.90f);
        GUI.Label(new Rect(cx - 70f * scale, topY - 22f * scale, 140f * scale, 18f * scale),
            "CAN  " + player.currentHealth, smallHudStyle);

        // Yeager Family exclusive Shifter gauge (strictly hidden for all other families)
        AOTAttackTitanShifter shifter = player.GetComponent<AOTAttackTitanShifter>();
        if (shifter != null && shifter.IsYeagerPlayer)
        {
            float shRatio = Mathf.Clamp01(shifter.ShifterPercent / 100f);
            float shW = clusterW * 0.62f;
            float shH = 10f * scale;
            float shX = cx - shW * 0.5f;
            float shY = topY - 40f * scale;
            Color shFill = shifter.IsTitanForm
                ? new Color(0.92f, 0.54f, 0.16f, 0.96f)
                : (shRatio >= 0.999f ? new Color(0.24f, 0.92f, 0.52f, 0.98f) : new Color(0.18f, 0.62f, 0.38f, 0.94f));
            DrawGoldFramedBar(new Rect(shX, shY, shW, shH), shRatio,
                shFill, new Color(0.75f, 1.0f, 0.85f, 0.40f), darkTrack, goldTrim, scale);
            smallHudStyle.normal.textColor = shRatio >= 0.999f ? new Color(0.55f, 1.0f, 0.72f, 0.98f) : new Color(0.84f, 0.94f, 0.88f, 0.92f);
            string shText = shifter.IsTitanForm
                ? $"ATTACK TITAN  %{Mathf.CeilToInt(shifter.ShifterPercent)}"
                : (shRatio >= 0.999f ? $"SHIFTER  %100  [{AOTAttackTitanShifter.TransformHotkey}]" : $"SHIFTER  %{Mathf.FloorToInt(shifter.ShifterPercent)}");
            GUI.Label(new Rect(shX, shY - 17f * scale, shW, 16f * scale), shText, smallHudStyle);
        }

        if (AOTSupplyStation.IsAnyInRange(player.transform))
        {
            string reloadKey = TitanKeybinds.Get(TitanKeybinds.Action.Reload).ToString();
            string supplyStatus = AOTProgression.MissionSuppliesRemaining > 0
                ? reloadKey + "  /  RESUPPLY"
                : "NO SUPPLIES";
            float promptWidth = Mathf.Min(280f * scale, Screen.width * 0.7f);
            Rect promptRect = new Rect((Screen.width - promptWidth) * 0.5f,
                topY - 62f * scale, promptWidth, 30f * scale);
            DrawCard(promptRect);
            combatNoticeStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(18f * scale));
            combatNoticeStyle.normal.textColor = new Color(0.9f, 0.8f, 0.58f);
            GUI.Label(promptRect, supplyStatus, combatNoticeStyle);
        }

        string combatNotice = player.CombatNotice;
        if (!string.IsNullOrEmpty(combatNotice))
        {
            float noticeWidth = Mathf.Min(560f * scale, Screen.width * 0.78f);
            Rect noticeRect = new Rect((Screen.width - noticeWidth) * 0.5f,
                topY - 102f * scale, noticeWidth, 34f * scale);
            DrawCard(noticeRect);
            combatNoticeStyle.fontSize = Mathf.RoundToInt(17f * scale);
            combatNoticeStyle.normal.textColor = player.IsReloading
                ? new Color(0.92f, 0.82f, 0.58f)
                : new Color(1f, 0.56f, 0.38f);
            GUI.Label(noticeRect, combatNotice, combatNoticeStyle);
        }

        GUI.Label(new Rect(Screen.width * 0.82f, 22f * scale, Screen.width * 0.15f, 32f * scale),
            FormatTime(AOTProgression.MissionElapsed), bodyStyle);
        DrawOptionalObjectivesHUD(scale);
    }

    static int GetBestPartyKills(int fallbackKills)
    {
        if (!AOTMultiplayer.IsConnected) return fallbackKills;
        var nm = Unity.Netcode.NetworkManager.Singleton;
        if (nm == null || !nm.IsListening) return fallbackKills;
        int best = 0;
        foreach (var client in nm.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            AOTNetworkPlayer np = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (np != null && np.MissionKills.Value > best) best = np.MissionKills.Value;
        }
        return best;
    }

    static Texture2D objectivesPillTex;

    static Texture2D GetObjectivesPillTexture()
    {
        if (objectivesPillTex != null) return objectivesPillTex;
        const int w = 256;
        const int h = 64;
        objectivesPillTex = new Texture2D(w, h, TextureFormat.ARGB32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp
        };
        float r = h * 0.5f - 1f;
        float cy = h * 0.5f;
        float border = 3.0f;
        Color fillCol = new Color(0.03f, 0.03f, 0.025f, 0.90f);
        Color borderCol = new Color(0.90f, 0.79f, 0.45f, 0.96f);
        Color clearCol = new Color(0f, 0f, 0f, 0f);

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float dist;
                if (x < r + 1f)
                {
                    float dx = x - (r + 1f);
                    float dy = y - cy;
                    dist = Mathf.Sqrt(dx * dx + dy * dy) - r;
                }
                else
                {
                    dist = Mathf.Abs(y - cy) - r;
                }

                if (dist > 1f)
                    objectivesPillTex.SetPixel(x, y, clearCol);
                else if (dist >= -border)
                {
                    float aa = Mathf.Clamp01(1f - dist);
                    Color c = borderCol;
                    c.a *= aa;
                    objectivesPillTex.SetPixel(x, y, c);
                }
                else
                    objectivesPillTex.SetPixel(x, y, fillCol);
            }
        }
        objectivesPillTex.Apply();
        return objectivesPillTex;
    }

    static void DrawCrestDiamond(Vector2 center, float size, Color color)
    {
        Color prev = GUI.color;
        Matrix4x4 prevMat = GUI.matrix;
        GUI.color = color;
        GUIUtility.RotateAroundPivot(45f, center);
        GUI.DrawTexture(new Rect(center.x - size * 0.5f, center.y - size * 0.5f, size, size), Texture2D.whiteTexture);
        GUI.matrix = prevMat;
        GUI.color = prev;
    }

    static void DrawObjectiveCheckbox(Rect rect, AOTObjectiveState state, float scale)
    {
        Color prev = GUI.color;
        float b = Mathf.Max(1.2f, 1.6f * scale);
        Color boxColor = state == AOTObjectiveState.Completed
            ? new Color(0.45f, 0.95f, 0.58f, 0.98f)
            : state == AOTObjectiveState.Failed
                ? new Color(0.95f, 0.38f, 0.34f, 0.98f)
                : new Color(0.96f, 0.96f, 0.94f, 0.96f);

        // Subtle dark drop shadow behind hollow checkbox
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(rect.x + 1f, rect.y + 1f, rect.width, b), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x + 1f, rect.yMax - b + 1f, rect.width, b), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x + 1f, rect.y + 1f, b, rect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - b + 1f, rect.y + 1f, b, rect.height), Texture2D.whiteTexture);

        // Crisp hollow outline
        GUI.color = boxColor;
        GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, b), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.yMax - b, rect.width, b), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.y, b, rect.height), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.xMax - b, rect.y, b, rect.height), Texture2D.whiteTexture);

        if (state == AOTObjectiveState.Completed)
        {
            GUI.color = new Color(0.32f, 0.88f, 0.50f, 0.92f);
            float pad = Mathf.Max(3f, 3.5f * scale);
            GUI.DrawTexture(new Rect(rect.x + pad, rect.y + pad, rect.width - pad * 2f, rect.height - pad * 2f), Texture2D.whiteTexture);
        }
        else if (state == AOTObjectiveState.Failed)
        {
            GUIStyle xStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(10, Mathf.RoundToInt(rect.height * 0.82f)),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            xStyle.normal.textColor = new Color(0.96f, 0.38f, 0.34f, 1f);
            GUI.color = Color.white;
            GUI.Label(rect, "×", xStyle);
        }

        GUI.color = prev;
    }

    static string FormatObjectiveBracketProgress(AOTObjectiveId id, int teamKills, int localKills, int bestKills)
    {
        switch (id)
        {
            case AOTObjectiveId.KillAllTitans:
                return "[" + teamKills + "/" + AOTOptionalObjectives.TotalMissionTitans + "]";
            case AOTObjectiveId.NoDamage:
                return (AOTOptionalObjectives.LocalTookDamage || AOTProgression.MissionDamageTaken > 0) ? "[Alındı]" : "[0 Hasar]";
            case AOTObjectiveId.NoSupplyStation:
                return AOTOptionalObjectives.LocalUsedSupply ? "[Kullanıldı]" : "[0]";
            case AOTObjectiveId.TopKiller:
                return bestKills > 0 ? "[" + localKills + "/" + bestKills + "]" : "[" + localKills + "]";
            default:
                return string.Empty;
        }
    }

    void DrawOptionalObjectivesHUD(float scale)
    {
        if (!AOTOptionalObjectives.HasActiveObjectives) return;
        var list = AOTOptionalObjectives.ActiveObjectives;

        int teamKills = AOTProgression.MissionTitanKills;
        int target = AOTProgression.MissionTitanTarget;
        int localKills = AOTProgression.MissionPersonalTitanKills;
        int bestKills = GetBestPartyKills(localKills);
        bool isMp = AOTMultiplayer.IsConnected;

        int completedCount = 0;
        for (int i = 0; i < list.Count; i++)
        {
            if (AOTOptionalObjectives.GetState(list[i], teamKills, target, localKills, bestKills, isMp, false) == AOTObjectiveState.Completed)
                completedCount++;
        }

        float pillW = Mathf.Clamp(295f * scale, 220f, Screen.width * 0.30f);
        float pillH = 38f * scale;
        float rightPad = 12f * scale;
        float pillX = Screen.width - pillW + 10f * scale; // slight bleed past right edge like AOTR reference
        float pillY = (AOTMultiplayer.IsConnected ? 116f : 92f) * scale;

        // Pill header with rounded left cap and gold border
        GUI.color = Color.white;
        GUI.DrawTexture(new Rect(pillX, pillY, pillW, pillH), GetObjectivesPillTexture());

        // Left gold diamond crest
        Vector2 crestCenter = new Vector2(pillX + 24f * scale, pillY + pillH * 0.5f);
        DrawCrestDiamond(crestCenter, 17f * scale, new Color(0.95f, 0.86f, 0.54f, 1f));
        DrawCrestDiamond(crestCenter, 11f * scale, new Color(0.05f, 0.04f, 0.03f, 1f));
        DrawCrestDiamond(crestCenter, 6f * scale, new Color(0.95f, 0.86f, 0.54f, 1f));

        GUIStyle headerTitle = new GUIStyle(bodyStyle)
        {
            fontSize = Mathf.Max(11, Mathf.RoundToInt(17f * scale)),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        headerTitle.normal.textColor = new Color(0.93f, 0.83f, 0.48f, 1f);
        GUI.Label(new Rect(pillX + 42f * scale, pillY, pillW * 0.60f, pillH), "GÖREVLER", headerTitle);

        GUIStyle headerCount = new GUIStyle(headerTitle)
        {
            fontSize = Mathf.Max(11, Mathf.RoundToInt(16f * scale)),
            alignment = TextAnchor.MiddleRight
        };
        headerCount.normal.textColor = new Color(0.96f, 0.92f, 0.78f, 1f);
        GUI.Label(new Rect(pillX, pillY, pillW - rightPad - 10f * scale, pillH), "[" + completedCount + "/" + list.Count + "]", headerCount);

        // Clean floating objective rows below pill (no background box)
        float rowH = 26f * scale;
        float rowStartY = pillY + pillH + 10f * scale;
        float checkSize = 16f * scale;

        GUIStyle rowText = new GUIStyle(bodyStyle)
        {
            fontSize = Mathf.Max(10, Mathf.RoundToInt(14f * scale)),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        GUIStyle rowShadow = new GUIStyle(rowText);
        rowShadow.normal.textColor = new Color(0f, 0f, 0f, 0.72f);

        for (int i = 0; i < list.Count; i++)
        {
            AOTObjectiveId id = list[i];
            AOTObjectiveState state = AOTOptionalObjectives.GetState(id, teamKills, target, localKills, bestKills, isMp, false);
            float ry = rowStartY + i * rowH;
            float rx = pillX + 12f * scale;

            DrawObjectiveCheckbox(new Rect(rx, ry + (rowH - checkSize) * 0.5f, checkSize, checkSize), state, scale);

            string line = AOTOptionalObjectives.GetTitle(id) + " " + FormatObjectiveBracketProgress(id, teamKills, localKills, bestKills);
            Rect textRect = new Rect(rx + checkSize + 10f * scale, ry, pillW - checkSize - 24f * scale, rowH);

            rowText.normal.textColor = state == AOTObjectiveState.Completed
                ? new Color(0.76f, 0.98f, 0.80f, 0.98f)
                : state == AOTObjectiveState.Failed
                    ? new Color(0.98f, 0.62f, 0.58f, 0.95f)
                    : new Color(0.97f, 0.97f, 0.95f, 0.98f);

            GUI.Label(new Rect(textRect.x + 1f, textRect.y + 1f, textRect.width, textRect.height), line, rowShadow);
            GUI.Label(textRect, line, rowText);
        }
    }

    static void DrawGoldOrnamentPeak(float centerX, float baseY, float scale, Color gold)
    {
        Color prev = GUI.color;
        GUI.color = gold;
        Texture2D tex = Texture2D.whiteTexture;
        GUI.DrawTexture(new Rect(centerX - 18f * scale, baseY - 2f * scale, 36f * scale, 2f * scale), tex);
        GUI.DrawTexture(new Rect(centerX - 10f * scale, baseY - 5f * scale, 20f * scale, 3f * scale), tex);
        GUI.DrawTexture(new Rect(centerX - 4f * scale, baseY - 9f * scale, 8f * scale, 4f * scale), tex);
        GUI.color = prev;
    }

    static void DrawGoldFramedBar(Rect rect, float ratio, Color fillColor, Color sheenColor, Color trackColor, Color borderColor, float scale)
    {
        Color prev = GUI.color;
        Texture2D tex = Texture2D.whiteTexture;
        float b = Mathf.Max(1.5f, 2f * scale);

        // Soft outer dark shadow
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(rect.x - b, rect.y + 1f * scale, rect.width + b * 2f, rect.height + b * 2f), tex);

        // Dark track interior
        GUI.color = trackColor;
        GUI.DrawTexture(rect, tex);

        // Main fill + top subtle sheen
        float fillW = Mathf.Clamp01(ratio) * rect.width;
        if (fillW > 0.5f)
        {
            GUI.color = fillColor;
            GUI.DrawTexture(new Rect(rect.x, rect.y, fillW, rect.height), tex);
            GUI.color = sheenColor;
            GUI.DrawTexture(new Rect(rect.x, rect.y, fillW, rect.height * 0.36f), tex);
        }

        // Gold border frame (top, bottom, left, right)
        GUI.color = borderColor;
        GUI.DrawTexture(new Rect(rect.x - b, rect.y - b, rect.width + b * 2f, b), tex);
        GUI.DrawTexture(new Rect(rect.x - b, rect.yMax, rect.width + b * 2f, b), tex);
        GUI.DrawTexture(new Rect(rect.x - b, rect.y, b, rect.height), tex);
        GUI.DrawTexture(new Rect(rect.xMax, rect.y, b, rect.height), tex);

        GUI.color = prev;
    }

    void DrawFamilyPage(float scale)
    {
        // Update spin reel deceleration animation (winner was ALREADY determined in TryRollSpin before animation started).
        if (familySpinning)
        {
            float elapsed = Time.unscaledTime - familySpinStartTime;
            float t = Mathf.Clamp01(elapsed / familySpinDuration);
            if (t >= 1f)
            {
                familySpinning = false;
                familySpinDisplay = familySpinTarget;
                familyHasResult = true;
                AudioClip chime = AOTAudioSynthesis.Get(AOTSoundEvent.TitanImpact);
                if (chime != null && AudioListener.volume > 0.01f)
                    AudioSource.PlayClipAtPoint(chime, Camera.main != null ? Camera.main.transform.position : Vector3.zero, 0.35f * AOTAudioSettings.EffectGain);
            }
            else if (Time.unscaledTime >= familyNextRollTick)
            {
                // Fast at start, smoothly slowing down near the end.
                float interval = Mathf.Lerp(0.045f, 0.30f, t * t);
                familyNextRollTick = Time.unscaledTime + interval;
                familySpinDisplay = AOTFamilySystem.GetRandomDisplayFamily();
            }
        }

        float pad = 42f * scale;
        float topY = Screen.height * 0.205f;
        float contentW = Screen.width - pad * 2f;
        float contentH = Screen.height - topY - 26f * scale;

        // Left column: Active Family + Spin Reel + Tier Odds
        float leftW = Mathf.Clamp(contentW * 0.36f, 300f * scale, 440f * scale);
        Rect spinCard = new Rect(pad, topY, leftW, contentH);
        DrawCard(spinCard);

        float lx = spinCard.x + 20f * scale;
        float lw = spinCard.width - 40f * scale;
        float ly = spinCard.y + 18f * scale;

        GUI.Label(new Rect(lx, ly, lw, 30f * scale), "FAMILY  •  SPIN", headingStyle);
        ly += 34f * scale;

        AOTFamilyId shownSelected = familySpinning ? familySpinPrevSelected : AOTFamilySystem.SelectedFamily;
        AOTFamilyDefinition equippedDef = AOTFamilySystem.GetDefinition(shownSelected);
        string equippedText = equippedDef != null
            ? "SEÇİLİ: " + equippedDef.UpperName + " (" + AOTFamilySystem.GetTierName(equippedDef.Tier) + ")"
            : "SEÇİLİ: YOK";
        Color equippedColor = equippedDef != null ? AOTFamilySystem.GetTierColor(equippedDef.Tier) : new Color(0.70f, 0.72f, 0.74f, 1f);
        GUIStyle eqStyle = new GUIStyle(bodyStyle) { fontStyle = FontStyle.Bold };
        eqStyle.normal.textColor = equippedColor;
        GUI.Label(new Rect(lx, ly, lw, 24f * scale), equippedText, eqStyle);
        ly += 26f * scale;

        int shownOwnedCount = familySpinning ? familySpinPrevOwnedCount : AOTFamilySystem.GetOwnedCount();
        GUI.Label(new Rect(lx, ly, lw, 22f * scale),
            "Mevcut Spin: " + AOTFamilySystem.AvailableSpins + "  •  Koleksiyon: " + shownOwnedCount + " / " + AOTFamilySystem.AllFamilies.Count,
            mutedStyle);
        ly += 32f * scale;

        // Spin Reel Display Box
        float reelH = 148f * scale;
        Rect reelRect = new Rect(lx, ly, lw, reelH);
        AOTFamilyDefinition displayDef = AOTFamilySystem.GetDefinition(
            familySpinning || familyHasResult ? familySpinDisplay : AOTFamilySystem.SelectedFamily);
        Color reelColor = displayDef != null ? AOTFamilySystem.GetTierColor(displayDef.Tier) : new Color(0.55f, 0.58f, 0.62f, 1f);

        GUI.color = new Color(reelColor.r, reelColor.g, reelColor.b, familySpinning ? 0.55f : 0.90f);
        GUI.DrawTexture(new Rect(reelRect.x - 2f, reelRect.y - 2f, reelRect.width + 4f, reelRect.height + 4f), Texture2D.whiteTexture);
        GUI.color = new Color(0.055f, 0.065f, 0.08f, 0.96f);
        GUI.DrawTexture(reelRect, Texture2D.whiteTexture);
        GUI.color = Color.white;

        GUIStyle reelTierStyle = new GUIStyle(mutedStyle) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        reelTierStyle.normal.textColor = reelColor;
        GUIStyle reelNameStyle = new GUIStyle(titleStyle) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(20, Mathf.RoundToInt(34f * scale)) };
        reelNameStyle.normal.textColor = reelColor;
        GUIStyle reelSubStyle = new GUIStyle(bodyStyle) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * scale)) };

        if (displayDef != null)
        {
            GUI.Label(new Rect(reelRect.x, reelRect.y + 18f * scale, reelRect.width, 22f * scale),
                AOTFamilySystem.GetTierName(displayDef.Tier), reelTierStyle);
            GUI.Label(new Rect(reelRect.x, reelRect.y + 42f * scale, reelRect.width, 48f * scale),
                displayDef.UpperName, reelNameStyle);
            string sub = familySpinning
                ? "ÇEVRİLİYOR…"
                : (familyHasResult ? (familySpinWasNew ? "★ YENİ FAMILY KAZANILDI!" : "KOLEKSİYONDA MEVCUT") : displayDef.PassiveTitle);
            reelSubStyle.normal.textColor = familyHasResult && familySpinWasNew ? new Color(0.98f, 0.84f, 0.34f, 1f) : new Color(0.84f, 0.86f, 0.88f, 1f);
            GUI.Label(new Rect(reelRect.x + 8f * scale, reelRect.y + 100f * scale, reelRect.width - 16f * scale, 26f * scale), sub, reelSubStyle);
        }
        else
        {
            GUI.Label(reelRect, "SPIN YAP", reelNameStyle);
        }
        ly += reelH + 14f * scale;

        bool canSpin = !familySpinning && AOTFamilySystem.AvailableSpins > 0;
        if (MenuButton(familySpinning ? "SPIN DÖNÜYOR…" : "SPIN  (" + AOTFamilySystem.AvailableSpins + ")",
            new Rect(lx, ly, lw, 46f * scale), canSpin, scale, canSpin))
        {
            AOTFamilyId prevSelected = AOTFamilySystem.SelectedFamily;
            int prevOwned = AOTFamilySystem.GetOwnedCount();
            if (AOTFamilySystem.TryRollSpin(out AOTFamilyId rolledId, out bool isNew))
            {
                familySpinPrevSelected = prevSelected;
                familySpinPrevOwnedCount = prevOwned;
                familySpinTarget = rolledId;
                familySpinWasNew = isNew;
                familySpinDisplay = AOTFamilySystem.GetRandomDisplayFamily();
                familySpinStartTime = Time.unscaledTime;
                familyNextRollTick = Time.unscaledTime;
                familySpinning = true;
                familyHasResult = false;
            }
        }
        ly += 54f * scale;

#if UNITY_EDITOR
        if (MenuButton("+10 TEST SPIN (EDITOR)", new Rect(lx, ly, lw, 30f * scale), false, scale, !familySpinning))
            AOTFamilySystem.AddSpins(10);
        ly += 38f * scale;
#endif

        // Tier Probabilities Legend (sums strictly to 100%)
        GUI.Label(new Rect(lx, ly, lw, 22f * scale), "TİER OLASILIKLARI", headingStyle);
        ly += 24f * scale;
        AOTFamilyTier[] allTiers = (AOTFamilyTier[])System.Enum.GetValues(typeof(AOTFamilyTier));
        GUIStyle chanceStyle = new GUIStyle(bodyStyle) { fontSize = Mathf.Max(11, Mathf.RoundToInt(12f * scale)) };
        for (int i = 0; i < allTiers.Length; i++)
        {
            AOTFamilyTier tier = allTiers[i];
            Color tc = AOTFamilySystem.GetTierColor(tier);
            GUI.color = tc;
            GUI.DrawTexture(new Rect(lx, ly + 5f * scale, 10f * scale, 10f * scale), Texture2D.whiteTexture);
            GUI.color = Color.white;
            chanceStyle.normal.textColor = tc;
            GUI.Label(new Rect(lx + 16f * scale, ly, lw * 0.6f, 20f * scale), AOTFamilySystem.GetTierName(tier), chanceStyle);
            chanceStyle.normal.textColor = new Color(0.88f, 0.90f, 0.92f, 1f);
            GUIStyle pctStyle = new GUIStyle(chanceStyle) { alignment = TextAnchor.MiddleRight };
            GUI.Label(new Rect(lx, ly, lw, 20f * scale), "%" + AOTFamilySystem.GetTierChancePercent(tier), pctStyle);
            ly += 22f * scale;
        }

        if (MenuButton("BACK", new Rect(lx, spinCard.yMax - 58f * scale, lw, 42f * scale), false, scale, !familySpinning))
            page = Page.Main;

        // Right column: Scrollable Collection of all 13 Families
        float rightX = spinCard.xMax + 18f * scale;
        float rightW = Screen.width - rightX - pad;
        Rect colCard = new Rect(rightX, topY, rightW, contentH);
        DrawCard(colCard);

        GUI.Label(new Rect(colCard.x + 20f * scale, colCard.y + 16f * scale, colCard.width - 40f * scale, 28f * scale),
            "FAMILY KOLEKSİYONU", headingStyle);

        Rect colViewport = new Rect(colCard.x + 14f * scale, colCard.y + 50f * scale, colCard.width - 28f * scale, colCard.height - 64f * scale);
        var families = AOTFamilySystem.AllFamilies;
        float rowH = 82f * scale;
        float rowGap = 10f * scale;
        float colCanvasH = families.Count * (rowH + rowGap) + 12f * scale;
        float maxColScroll = Mathf.Max(0f, colCanvasH - colViewport.height);

        Event ev = Event.current;
        if (ev != null && ev.type == EventType.ScrollWheel && colViewport.Contains(ev.mousePosition))
        {
            familyCollectionScrollY = Mathf.Clamp(familyCollectionScrollY + ev.delta.y * 42f * scale, 0f, maxColScroll);
            ev.Use();
        }
        familyCollectionScrollY = Mathf.Clamp(familyCollectionScrollY, 0f, maxColScroll);

        Vector2 colScroll = GUI.BeginScrollView(colViewport, new Vector2(0f, familyCollectionScrollY),
            new Rect(0f, 0f, colViewport.width - 14f * scale, colCanvasH), false, false, GUIStyle.none, GUIStyle.none);
        familyCollectionScrollY = colScroll.y;

        float itemW = colViewport.width - 18f * scale;
        GUIStyle famNameStyle = new GUIStyle(headingStyle) { fontSize = Mathf.Max(13, Mathf.RoundToInt(16f * scale)) };
        GUIStyle famDescStyle = new GUIStyle(bodyStyle) { wordWrap = true, fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * scale)) };

        for (int i = 0; i < families.Count; i++)
        {
            AOTFamilyDefinition def = families[i];
            bool hideReveal = familySpinning && familySpinWasNew && def.Id == familySpinTarget;
            bool owned = !hideReveal && AOTFamilySystem.IsOwned(def.Id);
            bool active = !familySpinning
                ? AOTFamilySystem.SelectedFamily == def.Id
                : familySpinPrevSelected == def.Id;
            Color tc = AOTFamilySystem.GetTierColor(def.Tier);

            Rect r = new Rect(2f, i * (rowH + rowGap), itemW, rowH);
            GUI.color = active
                ? new Color(tc.r, tc.g, tc.b, 0.85f)
                : (owned ? new Color(tc.r, tc.g, tc.b, 0.42f) : new Color(0.25f, 0.27f, 0.30f, 0.35f));
            GUI.DrawTexture(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f), Texture2D.whiteTexture);
            GUI.color = owned ? new Color(0.07f, 0.08f, 0.10f, 0.94f) : new Color(0.04f, 0.045f, 0.055f, 0.82f);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;

            // Tier color bar
            GUI.color = owned ? tc : new Color(tc.r, tc.g, tc.b, 0.32f);
            GUI.DrawTexture(new Rect(r.x, r.y, 5f * scale, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            famNameStyle.normal.textColor = owned ? tc : new Color(0.55f, 0.57f, 0.60f, 1f);
            GUI.Label(new Rect(r.x + 14f * scale, r.y + 8f * scale, r.width - 140f * scale, 22f * scale),
                def.UpperName + "  •  " + AOTFamilySystem.GetTierName(def.Tier) + "  •  " + def.PassiveTitle, famNameStyle);

            famDescStyle.normal.textColor = owned ? new Color(0.86f, 0.88f, 0.90f, 1f) : new Color(0.50f, 0.52f, 0.56f, 1f);
            GUI.Label(new Rect(r.x + 14f * scale, r.y + 32f * scale, r.width - 140f * scale, 44f * scale),
                def.PassiveDescription, famDescStyle);

            Rect btnR = new Rect(r.xMax - 116f * scale, r.y + (r.height - 34f * scale) * 0.5f, 102f * scale, 34f * scale);
            if (active)
            {
                MenuButton("AKTİF", btnR, true, scale, false);
            }
            else if (owned)
            {
                if (MenuButton("SEÇ", btnR, false, scale, !familySpinning))
                {
                    AOTFamilySystem.SelectFamily(def.Id);
                    familyHasResult = false;
                }
            }
            else
            {
                MenuButton("KİLİTLİ", btnR, false, scale, false);
            }
        }
        GUI.EndScrollView();
    }

    static void DrawSegmentedBladeBar(Rect rect, int current, int maximum, Color fillColor, Color sheenColor, Color trackColor, Color borderColor, float scale)
    {
        Color prev = GUI.color;
        Texture2D tex = Texture2D.whiteTexture;
        float b = Mathf.Max(1.5f, 2f * scale);
        int segments = Mathf.Clamp(maximum, 1, 12);
        float gap = Mathf.Max(1.5f, 2.5f * scale);
        float segW = (rect.width - gap * (segments - 1)) / segments;

        // Soft outer shadow
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(new Rect(rect.x - b, rect.y + 1f * scale, rect.width + b * 2f, rect.height + b * 2f), tex);

        // Recessed track
        GUI.color = trackColor;
        GUI.DrawTexture(rect, tex);

        for (int i = 0; i < segments; i++)
        {
            Rect seg = new Rect(rect.x + i * (segW + gap), rect.y, segW, rect.height);
            if (i < current)
            {
                GUI.color = fillColor;
                GUI.DrawTexture(seg, tex);
                GUI.color = sheenColor;
                GUI.DrawTexture(new Rect(seg.x, seg.y, seg.width, seg.height * 0.38f), tex);
            }
            else
            {
                GUI.color = new Color(0.14f, 0.12f, 0.14f, 0.72f);
                GUI.DrawTexture(seg, tex);
            }
        }

        // Bottom & side gold trim matching AOTR blade gauge
        GUI.color = borderColor;
        GUI.DrawTexture(new Rect(rect.x - b, rect.yMax, rect.width + b * 2f, b), tex);
        GUI.DrawTexture(new Rect(rect.x - b, rect.y, b, rect.height + b), tex);
        GUI.DrawTexture(new Rect(rect.xMax, rect.y, b, rect.height + b), tex);

        GUI.color = prev;
    }

    void DrawSlider(string label, string key, float x, float y, float scale)
    {
        float defaultValue = key == "AOT_MusicVolume" ? 0.75f : 1f;
        float value = PlayerPrefs.GetFloat(key, defaultValue);
        GUI.Label(new Rect(x, y, 150f * scale, 30f * scale), label, bodyStyle);
        float next = GUI.HorizontalSlider(new Rect(x + 160f * scale, y + 8f * scale, 300f * scale, 22f * scale), value, 0f, 1f);
        GUI.Label(new Rect(x + 480f * scale, y, 90f * scale, 30f * scale), Mathf.RoundToInt(next * 100f) + "%", bodyStyle);
        if (Mathf.Approximately(next, value)) return;
        PlayerPrefs.SetFloat(key, next);
        PlayerPrefs.Save();
        RefreshAudioSettings();
    }

    void DrawCard(Rect rect)
    {
        GUI.DrawTexture(rect, cardTexture);
        GUI.DrawTexture(new Rect(rect.x, rect.y, 2f, rect.height), goldTexture);
    }

    bool MenuButton(string label, Rect rect, bool selected, float scale, bool enabled = true)
    {
        GUIStyle style = selected ? selectedButtonStyle : buttonStyle;
        style.fontSize = Mathf.RoundToInt(16f * scale);
        Color old = GUI.color;
        if (!enabled) GUI.color = new Color(1f, 1f, 1f, 0.38f);
        bool clicked = GUI.Button(rect, label, style);
        GUI.color = old;
        return clicked && enabled;
    }

    void StartMission()
    {
        if (!AOTProgression.IsMissionUnlocked(selectedRank)) return;
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.AreAllPartyMembersEligibleForMission(selectedRank, out _)) return;
        if (AOTMultiplayer.StartSharedMission(selectedRank))
        {
            missionPresenceStartUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return;
        }
        AOTProgression.BeginMission(selectedRank);
        missionPresenceStartUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        UpdateDiscordPresence();
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        SceneManager.LoadScene("ShiganshinaDistrict");
    }

    public static void SetMenuPageToMain()
    {
        if (instance != null) instance.page = Page.Main;
    }

    public static void RefreshRuntimeReferences()
    {
        if (instance == null) return;
        instance.player = AOTMultiplayer.IsConnected
            ? AOTMultiplayer.LocalPlayer
            : FindAnyObjectByType<TitanPlayerController>();
        if (instance.player == null) instance.player = FindAnyObjectByType<TitanPlayerController>();
        instance.odm = instance.player != null ? instance.player.odmController : null;
        instance.sceneReady = instance.player != null;
    }

    public static void HandlePartyDisconnected(string message = null)
    {
        if (instance == null) return;
        AOTProgression.CancelMission();
        AOTProgression.ClearLatestMultiplayerResults();

        instance.player = null;
        instance.odm = null;
        instance.sceneReady = false;
        instance.menuScene = true;
        instance.resultShown = false;
        instance.page = Page.Main;
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        string activeScene = SceneManager.GetActiveScene().name;
        if (!string.Equals(activeScene, "AOTMenu", System.StringComparison.OrdinalIgnoreCase))
        {
            SceneManager.LoadScene("AOTMenu");
            return;
        }

        instance.SetupAmbience(false);
        instance.SetMusicForMenu(true);
    }

    void UpdateDiscordPresence()
    {
        string modeLabel = AOTMultiplayer.IsConnected
            ? (AOTMultiplayer.IsHost ? " • Host" : " • Join")
            : string.Empty;

        if (menuScene || !AOTProgression.MissionActive)
        {
            string menuState = AOTMultiplayer.IsConnected
                ? (AOTMultiplayer.IsHost ? "Multiplayer • Host" : "Multiplayer • Join")
                : "Shiganshina için hazırlanıyor";
            AOTDiscordPresence.SetActivity("Ana Menüde", menuState, 0);
            return;
        }

        if (resultShown)
        {
            AOTDiscordPresence.SetActivity(missionSuccess ? "Görev Tamamlandı" : "Görev Başarısız",
                RankLabels[(int)AOTProgression.SelectedMission] + modeLabel + " • " + AOTProgression.MissionTitanKills + " Titan",
                missionPresenceStartUnix);
            return;
        }

        long start = missionPresenceStartUnix > 0 ? missionPresenceStartUnix :
            System.DateTimeOffset.UtcNow.ToUnixTimeSeconds() - Mathf.FloorToInt(AOTProgression.MissionElapsed);
        AOTDiscordPresence.SetActivity("Shiganshina Bölgesinde",
            RankLabels[(int)AOTProgression.SelectedMission] + modeLabel + " • Titan " +
            AOTProgression.MissionTitanKills + "/" + AOTProgression.MissionTitanTarget,
            start);
    }

    void CaptureRebind()
    {
        if (Time.frameCount <= rebindArmedFrame)
            return;

        if (Input.GetKeyDown(KeyCode.Escape))
        {
            waitingForKey = false;
            return;
        }

        foreach (KeyCode key in System.Enum.GetValues(typeof(KeyCode)))
        {
            if (key == KeyCode.None || key == KeyCode.Escape || (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6))
                continue;
            if (!Input.GetKeyDown(key)) continue;
            TitanKeybinds.Set(waitingAction, key);
            waitingForKey = false;
            return;
        }

        bool isAttack = waitingAction == TitanKeybinds.Action.Attack;
        bool isHook = waitingAction == TitanKeybinds.Action.LeftHook || waitingAction == TitanKeybinds.Action.RightHook;
        if (isAttack || isHook)
        {
            for (int i = 0; i <= 6; i++)
            {
                if (!Input.GetMouseButtonDown(i)) continue;
                TitanKeybinds.Set(waitingAction, (KeyCode)((int)KeyCode.Mouse0 + i));
                waitingForKey = false;
                return;
            }
        }
    }

    static int FindCurrentResolutionIndex(int width, int height)
    {
        Resolution[] resolutions = Screen.resolutions;
        for (int i = 0; i < resolutions.Length; i++)
            if (resolutions[i].width == width && resolutions[i].height == height) return i;
        return Mathf.Max(0, resolutions.Length - 1);
    }

    static string FormatTime(float seconds)
    {
        int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
        return (total / 60).ToString("00") + ":" + (total % 60).ToString("00");
    }

    void BuildTextures()
    {
        darkTexture = MakeTexture(new Color(0.025f, 0.034f, 0.045f, 0.93f));
        panelTexture = MakeTexture(new Color(0.05f, 0.065f, 0.078f, 0.87f));
        cardTexture = MakeTexture(new Color(0.075f, 0.092f, 0.1f, 0.96f));
        buttonTexture = MakeTexture(new Color(0.11f, 0.13f, 0.14f, 0.98f));
        buttonHoverTexture = MakeTexture(new Color(0.21f, 0.16f, 0.105f, 1f));
        selectedTexture = MakeTexture(new Color(0.38f, 0.25f, 0.12f, 1f));
        goldTexture = MakeTexture(new Color(0.75f, 0.56f, 0.28f, 1f));
        nodeCircleFillTex = MakeCircleTexture(128, false);
        nodeCircleRingTex = MakeCircleTexture(128, true);
        nodeDiamondFillTex = MakeDiamondTexture(128, false);
        nodeDiamondRingTex = MakeDiamondTexture(128, true);
    }

    static Texture2D MakeCircleTexture(int size, bool ringOnly)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
        float c = (size - 1) * 0.5f;
        float outerR = c - 1.5f;
        float innerR = outerR - 4.2f;
        float secondOuterR = outerR - 8.5f;
        float secondInnerR = secondOuterR - 2.0f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                float a;
                if (!ringOnly)
                {
                    a = Mathf.Clamp01(outerR - d + 0.5f);
                }
                else
                {
                    float outerRing = Mathf.Clamp01(outerR - d + 0.8f) * Mathf.Clamp01(d - innerR + 0.8f);
                    float innerRing = Mathf.Clamp01(secondOuterR - d + 0.6f) * Mathf.Clamp01(d - secondInnerR + 0.6f) * 0.7f;
                    a = Mathf.Clamp01(Mathf.Max(outerRing, innerRing));
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D MakeDiamondTexture(int size, bool ringOnly)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Bilinear };
        float c = (size - 1) * 0.5f;
        float outerR = c - 2f;
        float innerR = outerR - 4.5f;
        float secondOuterR = outerR - 9.5f;
        float secondInnerR = secondOuterR - 2.2f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Abs(x - c) + Mathf.Abs(y - c);
                float a;
                if (!ringOnly)
                {
                    a = Mathf.Clamp01(outerR - d + 0.8f);
                }
                else
                {
                    float outerRing = Mathf.Clamp01(outerR - d + 0.8f) * Mathf.Clamp01(d - innerR + 0.8f);
                    float innerRing = Mathf.Clamp01(secondOuterR - d + 0.6f) * Mathf.Clamp01(d - secondInnerR + 0.6f) * 0.72f;
                    a = Mathf.Clamp01(Mathf.Max(outerRing, innerRing));
                }
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
            }
        }
        tex.Apply();
        return tex;
    }

    Texture2D cardTexture;
    static Texture2D MakeTexture(Color color)
    {
        Texture2D texture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        texture.hideFlags = HideFlags.HideAndDontSave;
        texture.SetPixel(0, 0, color);
        texture.Apply();
        return texture;
    }

    void DestroyTextures()
    {
        if (darkTexture != null) Destroy(darkTexture);
        if (panelTexture != null) Destroy(panelTexture);
        if (cardTexture != null) Destroy(cardTexture);
        if (buttonTexture != null) Destroy(buttonTexture);
        if (buttonHoverTexture != null) Destroy(buttonHoverTexture);
        if (selectedTexture != null) Destroy(selectedTexture);
        if (goldTexture != null) Destroy(goldTexture);
        if (nodeCircleFillTex != null) Destroy(nodeCircleFillTex);
        if (nodeCircleRingTex != null) Destroy(nodeCircleRingTex);
        if (nodeDiamondFillTex != null) Destroy(nodeDiamondFillTex);
        if (nodeDiamondRingTex != null) Destroy(nodeDiamondRingTex);
    }

    void EnsureStyles(float scale)
    {
        if (titleStyle != null)
        {
            titleStyle.fontSize = Mathf.RoundToInt(38f * scale);
            headingStyle.fontSize = Mathf.RoundToInt(21f * scale);
            bodyStyle.fontSize = Mathf.RoundToInt(16f * scale);
            mutedStyle.fontSize = Mathf.RoundToInt(13f * scale);
            combatNoticeStyle.fontSize = Mathf.RoundToInt(17f * scale);
            return;
        }
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        titleStyle = NewStyle(font, 38, FontStyle.Bold, new Color(0.92f, 0.86f, 0.69f), TextAnchor.MiddleLeft);
        headingStyle = NewStyle(font, 21, FontStyle.Bold, new Color(0.86f, 0.7f, 0.43f), TextAnchor.MiddleLeft);
        bodyStyle = NewStyle(font, 16, FontStyle.Normal, new Color(0.88f, 0.9f, 0.88f), TextAnchor.MiddleLeft);
        mutedStyle = NewStyle(font, 13, FontStyle.Normal, new Color(0.62f, 0.68f, 0.67f), TextAnchor.MiddleLeft);
        combatNoticeStyle = NewStyle(font, 17, FontStyle.Bold, new Color(1f, 0.56f, 0.38f), TextAnchor.MiddleCenter);
        buttonStyle = NewStyle(font, 16, FontStyle.Bold, Color.white, TextAnchor.MiddleCenter);
        buttonStyle.normal.background = buttonTexture;
        buttonStyle.hover.background = buttonHoverTexture;
        buttonStyle.active.background = selectedTexture;
        buttonStyle.padding = new RectOffset(8, 8, 4, 4);
        selectedButtonStyle = new GUIStyle(buttonStyle);
        selectedButtonStyle.normal.background = selectedTexture;
        selectedButtonStyle.normal.textColor = Color.white;
        cardStyle = NewStyle(font, 16, FontStyle.Normal, Color.white, TextAnchor.MiddleLeft);
    }

    static GUIStyle NewStyle(Font font, int size, FontStyle fontStyle, Color color, TextAnchor alignment)
    {
        return new GUIStyle(GUI.skin.label)
        {
            font = font,
            fontSize = size,
            fontStyle = fontStyle,
            alignment = alignment,
            wordWrap = true,
            normal = { textColor = color }
        };
    }
}
