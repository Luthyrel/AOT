using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Connects the existing Eren, ODM and Titan components to the mission flow.</summary>
public sealed class AOTGameRuntime : MonoBehaviour
{
    enum Page { Main, Missions, Party, Equipment, SkillTree, Settings, Stats, Profile, Leaderboards, Results }
    static AOTGameRuntime instance;
    public static bool IsRunning => instance != null;
    public static bool IsMenuOpen => instance != null && instance.menuScene;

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
    bool fullscreen;
    int resolutionIndex;
    TitanKeybinds.Action waitingAction;
    int qualityIndex;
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

    void OnDestroy()
    {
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

    void ConfigureTitans(string sceneName)
    {
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost) return;
        TitanHealth[] placed = FindObjectsByType<TitanHealth>();
        int targetCount = AOTProgression.MissionTitanTarget;
        int active = 0;
        for (int i = 0; i < placed.Length; i++)
        {
            TitanHealth titan = placed[i];
            if (titan == null) continue;
            if (active >= targetCount) { titan.gameObject.SetActive(false); continue; }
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

        if (active >= targetCount) return;
        GameObject prefab = Resources.Load<GameObject>("AOTBasicTitan");
        if (prefab == null) return;
        for (int i = active; i < targetCount; i++)
        {
            Vector3 position = GetTitanSpawnPoint(i, targetCount);
            Quaternion rotation = Quaternion.LookRotation(new Vector3(-position.x, 0f, -position.z).normalized);
            GameObject spawned = Instantiate(prefab, position, rotation);
            spawned.name = "Mission Titan " + (i + 1);
            TitanHealth health = spawned.GetComponent<TitanHealth>();
            if (health != null) health.ConfigureForMission(AOTProgression.GetTitanHealth(AOTProgression.SelectedMission));
            TitanAI ai = spawned.GetComponent<TitanAI>();
            if (ai != null) ai.moveSpeed = AOTProgression.GetTitanMoveSpeed(AOTProgression.SelectedMission);
            if (AOTMultiplayer.IsConnected)
            {
                Unity.Netcode.NetworkObject networkObject = spawned.GetComponent<Unity.Netcode.NetworkObject>();
                if (networkObject != null) networkObject.Spawn();
            }
        }
    }

    Vector3 GetTitanSpawnPoint(int index, int count)
    {
        float baseAngle = index * 2.39996323f;
        float baseRadius = Mathf.Lerp(78f, 220f, (index + 0.5f) / Mathf.Max(1f, count));

        // Try nearby points in a deterministic spiral. Roof/body colliders are
        // rejected so Titans are never placed on top of residential houses.
        for (int attempt = 0; attempt < 32; attempt++)
        {
            float radiusOffset = attempt == 0 ? 0f :
                ((attempt + 1) / 2) * (attempt % 2 == 1 ? 4f : -4f);
            float angle = baseAngle + attempt * 0.37f;
            float radius = Mathf.Clamp(baseRadius + radiusOffset, 72f, 220f);
            Vector3 candidate = new Vector3(Mathf.Sin(angle) * radius, 0f, Mathf.Cos(angle) * radius);
            if (TryGetTitanSpawnGround(candidate, out Vector3 grounded))
                return grounded;
        }

        // Outer ring is clear of both residential belts and the inside face of
        // the district wall; scan it before using the final safe fallback.
        for (int attempt = 0; attempt < 72; attempt++)
        {
            float angle = baseAngle + attempt * (Mathf.PI * 2f / 72f);
            Vector3 candidate = new Vector3(Mathf.Sin(angle) * 220f, 0f, Mathf.Cos(angle) * 220f);
            if (TryGetTitanSpawnGround(candidate, out Vector3 grounded))
                return grounded;
        }

        return new Vector3(Mathf.Sin(baseAngle) * 220f, 0.15f, Mathf.Cos(baseAngle) * 220f);
    }

    static bool TryGetTitanSpawnGround(Vector3 candidate, out Vector3 grounded)
    {
        grounded = default;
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
            if (IsResidentialHouse(hit.collider.transform)) return false;

            if (IsTitanSpawnGroundCollider(hit))
            {
                grounded = hit.point + Vector3.up * 0.15f;
                return IsSpawnClearOfHouses(grounded);
            }

            if (!hasFallback && hit.normal.y >= 0.7f)
            {
                fallback = hit;
                hasFallback = true;
            }
        }

        if (!hasFallback) return false;
        grounded = fallback.point + Vector3.up * 0.15f;
        return IsSpawnClearOfHouses(grounded);
    }

    static bool IsTitanSpawnGroundCollider(RaycastHit hit)
    {
        if (hit.collider is TerrainCollider) return true;
        string objectName = hit.collider.gameObject.name;
        if (objectName == "Surrounding Hills") return true;
        return hit.normal.y >= 0.7f &&
            (objectName.IndexOf("Ground", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
             objectName.IndexOf("Terrain", System.StringComparison.OrdinalIgnoreCase) >= 0);
    }

    static bool IsSpawnClearOfHouses(Vector3 point)
    {
        Collider[] nearby = Physics.OverlapSphere(point + Vector3.up * 1.5f, 1.5f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        foreach (Collider collider in nearby)
            if (collider != null && IsResidentialHouse(collider.transform)) return false;
        return true;
    }

    static bool IsResidentialHouse(Transform candidate)
    {
        for (Transform current = candidate; current != null; current = current.parent)
        {
            string objectName = current.name;
            if (objectName.StartsWith("Shiganshina House ", System.StringComparison.Ordinal) ||
                objectName.StartsWith("Existing House Model | Outer Ward ", System.StringComparison.Ordinal))
                return true;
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
        if (player != null && player.isDead) FinishMission(false);
        else if (AOTProgression.MissionTitanKills >= AOTProgression.MissionTitanTarget) FinishMission(true);
    }

    void FinishMission(bool success)
    {
        if (resultShown) return;
        missionSuccess = success;
        if (AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost)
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
        resultShown = true;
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
        instance.FinishMission(success);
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
            case Page.Settings: DrawSettings(scale); break;
            case Page.Stats: DrawStats(scale); break;
            case Page.Profile: DrawProfile(scale); break;
            case Page.Leaderboards: DrawLeaderboards(scale); break;
        }
    }

    void DrawMainMenu(float scale)
    {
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
        if (MenuButton("STATS", new Rect(x, y + 176f * scale, 168f * scale, 46f * scale), false, scale)) page = Page.Stats;
        if (MenuButton("PROFILE", new Rect(x + 182f * scale, y + 176f * scale, 168f * scale, 46f * scale), false, scale)) page = Page.Profile;
        if (MenuButton("SETTINGS", new Rect(x, y + 230f * scale, 350f * scale, 46f * scale), false, scale)) page = Page.Settings;
        if (MenuButton("FRIEND PARTY  /  CO-OP", new Rect(x, y + 284f * scale, 350f * scale, 46f * scale), false, scale)) page = Page.Party;
        GUI.Label(new Rect(x - 100f * scale, y + 340f * scale, 550f * scale, 28f * scale), "One district. One purpose. Humanity moves forward.", mutedStyle);
        DrawOnlineProfile(scale);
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
            GUI.Label(new Rect(x + 18f * scale, y + 110f * scale, width - 36f * scale, 48f * scale),
                "No local-only leaderboard is shown.", mutedStyle);
        }
        else if (!online.IsReady)
        {
            GUI.Label(new Rect(x + 18f * scale, y + 49f * scale, width - 36f * scale, 90f * scale),
                online.Status, mutedStyle);
        }
        else if (online.NeedsNickname || editingNickname)
        {
            GUI.Label(new Rect(x + 18f * scale, y + 48f * scale, width - 36f * scale, 28f * scale),
                online.NeedsNickname ? "Choose your unique nickname" : "Change nickname (old names stay reserved)", bodyStyle);
            nicknameDraft = GUI.TextField(new Rect(x + 18f * scale, y + 83f * scale, width - 36f * scale, 34f * scale),
                nicknameDraft ?? string.Empty, 16);
            if (MenuButton(online.IsBusy ? "SAVING…" : "SAVE ONLINE NICKNAME",
                new Rect(x + 18f * scale, y + 126f * scale, width - 36f * scale, 34f * scale), true, scale,
                !online.IsBusy))
                SaveNicknameAsync(online);
            GUI.Label(new Rect(x + 18f * scale, y + 165f * scale, width - 36f * scale, 32f * scale),
                online.Status, mutedStyle);
        }
        else
        {
            GUI.Label(new Rect(x + 18f * scale, y + 50f * scale, width - 36f * scale, 30f * scale),
                "SCOUT  /  " + online.Nickname, bodyStyle);
            if (MenuButton("CHANGE NICKNAME", new Rect(x + 18f * scale, y + 86f * scale, width - 36f * scale, 34f * scale), false, scale))
            {
                editingNickname = true;
                nicknameDraft = online.Nickname;
            }
            if (MenuButton("ONLINE LEADERBOARDS", new Rect(x + 18f * scale, y + 130f * scale, width - 36f * scale, 34f * scale), true, scale))
            {
                page = Page.Leaderboards;
                _ = online.RefreshLeaderboardsAsync();
            }
            GUI.Label(new Rect(x + 18f * scale, y + 169f * scale, width - 36f * scale, 28f * scale), online.Status, mutedStyle);
        }
        if (online.IsReady && online.NeedsNickname && !editingNickname)
        {
            // The first-run name prompt stays available until a unique cloud name is saved.
            editingNickname = true;
            nicknameDraft = string.Empty;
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
        GUI.Label(new Rect(rx + 24f * scale, y + 111f * scale, 430f * scale, 36f * scale), "TITANS  /  " + AOTProgression.GetTitanCount(selectedRank), bodyStyle);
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
            new Rect(rx, y + 320f * scale, 250f * scale, 56f * scale), true, scale, canDeploy))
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
            DrawCard(new Rect(x, cardY, Screen.width * 0.66f, 64f * scale));
            GUI.Label(new Rect(x + 18f * scale, cardY + 8f * scale, 280f * scale, 28f * scale), labels[i], headingStyle);
            GUI.Label(new Rect(x + 18f * scale, cardY + 35f * scale, 460f * scale, 23f * scale), details[i], mutedStyle);
            GUI.Label(new Rect(x + Screen.width * 0.48f, cardY + 17f * scale, 100f * scale, 32f * scale),
                AOTProgression.GetGradeName(AOTProgression.GetGrade(stats[i])), headingStyle);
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
        float canvasH = 1580f * scale;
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
        Vector2 pFastReload = new Vector2(passiveX, 140f * scale);
        Vector2 pSavior = new Vector2(passiveX, 360f * scale);
        Vector2 pGasSaver = new Vector2(passiveX, 580f * scale);
        Vector2 pTitanSense = new Vector2(passiveX, 815f * scale);
        Vector2 pAutoNape = new Vector2(passiveX, 1055f * scale);

        DrawStraightVerticalLine(passiveX, pFastReload.y, pSavior.y, AOTSkillSystem.IsUnlocked(AOTSkillId.FastReload), scale);
        DrawStraightVerticalLine(passiveX, pSavior.y, pGasSaver.y, AOTSkillSystem.IsUnlocked(AOTSkillId.Savior), scale);
        DrawStraightVerticalLine(passiveX, pGasSaver.y, pTitanSense.y, AOTSkillSystem.IsUnlocked(AOTSkillId.GasSaver), scale);
        DrawStraightVerticalLine(passiveX, pTitanSense.y, pAutoNape.y, AOTSkillSystem.IsUnlocked(AOTSkillId.TitanSense), scale);

        DrawAOTRSkillNode(AOTSkillId.FastReload, pFastReload, 108f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.Savior, pSavior, 108f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.GasSaver, pGasSaver, 108f * scale, false, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.TitanSense, pTitanSense, 134f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.AutoNapeLock, pAutoNape, 134f * scale, false, scale, interactive);

        // Active Skills — straight vertical line downward
        Vector2 aWeakPoint = new Vector2(activeX, 140f * scale);
        Vector2 aBladeSwap = new Vector2(activeX, 395f * scale);
        Vector2 aInstantRevive = new Vector2(activeX, 665f * scale);
        Vector2 aSharpReflex = new Vector2(activeX, 940f * scale);
        Vector2 aDeadlyStrike = new Vector2(activeX, 1190f * scale);
        Vector2 aLastGas = new Vector2(activeX, 1420f * scale);

        DrawStraightVerticalLine(activeX, aWeakPoint.y, aBladeSwap.y, AOTSkillSystem.IsUnlocked(AOTSkillId.WeakPointSense), scale);
        DrawStraightVerticalLine(activeX, aBladeSwap.y, aInstantRevive.y, AOTSkillSystem.IsUnlocked(AOTSkillId.EmergencyBladeSwap), scale);
        DrawStraightVerticalLine(activeX, aInstantRevive.y, aSharpReflex.y, AOTSkillSystem.IsUnlocked(AOTSkillId.InstantRevive), scale);
        DrawStraightVerticalLine(activeX, aSharpReflex.y, aDeadlyStrike.y, AOTSkillSystem.IsUnlocked(AOTSkillId.SharpReflex), scale);
        DrawStraightVerticalLine(activeX, aDeadlyStrike.y, aLastGas.y, AOTSkillSystem.IsUnlocked(AOTSkillId.DeadlyStrike), scale);

        DrawAOTRSkillNode(AOTSkillId.WeakPointSense, aWeakPoint, 118f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.EmergencyBladeSwap, aBladeSwap, 118f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.InstantRevive, aInstantRevive, 132f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.SharpReflex, aSharpReflex, 142f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.DeadlyStrike, aDeadlyStrike, 136f * scale, true, scale, interactive);
        DrawAOTRSkillNode(AOTSkillId.LastGas, aLastGas, 130f * scale, true, scale, interactive);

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

    void DrawSettings(float scale)
    {
        float x = Screen.width * 0.17f;
        float y = Screen.height * 0.24f;
        GUI.Label(new Rect(x, y - 42f * scale, 850f * scale, 36f * scale), "SETTINGS", headingStyle);
        DrawSlider("MASTER", "AOT_MasterVolume", x, y, scale);
        DrawSlider("MUSIC", "AOT_MusicVolume", x, y + 55f * scale, scale);
        DrawSlider("EFFECTS", "AOT_EffectsVolume", x, y + 110f * scale, scale);
        float sensitivity = PlayerPrefs.GetFloat("TitanMouseSensitivity", 2f);
        GUI.Label(new Rect(x, y + 170f * scale, 180f * scale, 30f * scale), "LOOK SENSITIVITY", bodyStyle);
        float changedSensitivity = GUI.HorizontalSlider(new Rect(x + 190f * scale, y + 180f * scale, 300f * scale, 22f * scale), sensitivity, 0.2f, 10f);
        if (!Mathf.Approximately(changedSensitivity, sensitivity))
        {
            PlayerPrefs.SetFloat("TitanMouseSensitivity", changedSensitivity);
            PlayerPrefs.Save();
            if (player != null) player.mouseSensitivity = changedSensitivity;
        }
        GUI.Label(new Rect(x + 510f * scale, y + 170f * scale, 90f * scale, 30f * scale), changedSensitivity.ToString("0.0"), bodyStyle);

        GUI.Label(new Rect(x, y + 218f * scale, 520f * scale, 34f * scale), "CONTROLS  /  CLICK TO REBIND", headingStyle);
        for (int i = 0; i < RebindActions.Length; i++)
        {
            int column = i % 2;
            int row = i / 2;
            Rect rect = new Rect(x + column * 310f * scale, y + (255f + row * 42f) * scale, 285f * scale, 34f * scale);
            string label = waitingForKey && waitingAction == RebindActions[i]
                ? RebindLabels[i] + "  /  PRESS KEY" : RebindLabels[i] + "  /  " + TitanKeybinds.Get(RebindActions[i]);
            if (MenuButton(label, rect, false, scale)) { waitingForKey = true; waitingAction = RebindActions[i]; }
        }
        string[] qualityNames = QualitySettings.names;
        if (qualityNames.Length == 0) qualityNames = new[] { "DEFAULT" };
        if (MenuButton("GRAPHICS  /  " + qualityNames[qualityIndex % qualityNames.Length],
            new Rect(x + 650f * scale, y + 255f * scale, 240f * scale, 42f * scale), false, scale))
        {
            qualityIndex = (qualityIndex + 1) % qualityNames.Length;
            QualitySettings.SetQualityLevel(qualityIndex, true);
            PlayerPrefs.SetInt("AOT_QualityLevel", qualityIndex);
            PlayerPrefs.Save();
        }
        if (MenuButton("DISPLAY  /  " + (fullscreen ? "FULLSCREEN" : "WINDOWED"),
            new Rect(x + 650f * scale, y + 307f * scale, 240f * scale, 42f * scale), false, scale))
        {
            fullscreen = !fullscreen;
            Screen.fullScreen = fullscreen;
            PlayerPrefs.SetInt("AOT_Fullscreen", fullscreen ? 1 : 0);
            PlayerPrefs.Save();
        }
        if (MenuButton("RESOLUTION  /  " + Screen.width + " × " + Screen.height,
            new Rect(x + 650f * scale, y + 359f * scale, 240f * scale, 42f * scale), false, scale))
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
        if (MenuButton("BACK", new Rect(x, Screen.height * 0.82f, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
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

        string levelUpNote = AOTSkillSystem.MissionLevelUps > 0
            ? "   •   LEVEL UP! (+" + AOTSkillSystem.MissionLevelUps + " SP)"
            : string.Empty;
        string[] rows = {
            "TOPLAM SÜRE  /  " + FormatTime(displayElapsed),
            "TAKIM TİTAN ÖLDÜRME  /  " + displayTeamKills + " / " + displayTarget,
            "BİREYSEL ÖLDÜRME  /  " + AOTProgression.MissionPersonalTitanKills + " Titan",
            "KAZANILAN ÖDÜL  /  " + missionReward + " CREDITS  •  " + AOTSkillSystem.MissionXpEarned + " XP" + levelUpNote,
            "SEVİYE  /  LVL " + AOTSkillSystem.Level + "  (" + AOTSkillSystem.CurrentXp + "/" + AOTSkillSystem.XpRequiredForNextLevel + " XP)"
        };
        for (int i = 0; i < rows.Length; i++)
            GUI.Label(new Rect(cx - 340f * scale, y + (114f + i * 34f) * scale, 680f * scale, 28f * scale), rows[i], bodyStyle);

        float tableY = y + 296f * scale;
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

    public static void HandlePartyDisconnected()
    {
        if (instance == null) return;
        AOTProgression.CancelMission();
        instance.player = FindAnyObjectByType<TitanPlayerController>();
        instance.odm = instance.player != null ? instance.player.odmController : null;
        instance.sceneReady = instance.player != null;
        instance.menuScene = true;
        instance.resultShown = false;
        instance.page = Page.Party;
        if (instance.player != null)
        {
            instance.player.isDead = false;
            instance.player.currentHealth = instance.player.maxHealth;
        }
        Time.timeScale = 0f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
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
        Event e = Event.current;
        if (e == null) return;
        if (e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
        {
            if (e.keyCode == KeyCode.Escape) waitingForKey = false;
            else { TitanKeybinds.Set(waitingAction, e.keyCode); waitingForKey = false; }
            e.Use();
        }
        else if (e.type == EventType.MouseDown &&
            (waitingAction == TitanKeybinds.Action.Attack || waitingAction == TitanKeybinds.Action.LeftHook || waitingAction == TitanKeybinds.Action.RightHook))
        {
            TitanKeybinds.Set(waitingAction, (KeyCode)((int)KeyCode.Mouse0 + e.button));
            waitingForKey = false;
            e.Use();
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
