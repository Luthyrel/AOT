using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Connects the existing Eren, ODM and Titan components to the mission flow.</summary>
public sealed class AOTGameRuntime : MonoBehaviour
{
    enum Page { Main, Missions, Party, Equipment, Settings, Stats, Profile, Leaderboards, Results }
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

        ConfigureTitans(scene.name);
        if (scene.name == "ShiganshinaDistrict") AOTSupplyStation.EnsureInScene();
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
        GUI.Label(new Rect(Screen.width * 0.73f, top + 12f * scale, Screen.width * 0.15f, 35f * scale),
            "GEAR  " + AOTProgression.OverallGradeName + "     ◆  " + AOTProgression.Currency, headingStyle);

        switch (page)
        {
            case Page.Main: DrawMainMenu(scale); break;
            case Page.Missions: DrawMissions(scale); break;
            case Page.Party: AOTMultiplayer.DrawPartyMenu(scale); break;
            case Page.Equipment: DrawEquipment(scale); break;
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
        if (MenuButton("PLAY  /  MISSIONS", new Rect(x, y, 350f * scale, 58f * scale), true, scale)) page = Page.Missions;
        if (MenuButton("EQUIPMENT DEVELOPMENT", new Rect(x, y + 72f * scale, 350f * scale, 52f * scale), false, scale)) page = Page.Equipment;
        if (MenuButton("STATS", new Rect(x, y + 138f * scale, 168f * scale, 48f * scale), false, scale)) page = Page.Stats;
        if (MenuButton("PROFILE", new Rect(x + 182f * scale, y + 138f * scale, 168f * scale, 48f * scale), false, scale)) page = Page.Profile;
        if (MenuButton("SETTINGS", new Rect(x, y + 204f * scale, 350f * scale, 48f * scale), false, scale)) page = Page.Settings;
        if (MenuButton("FRIEND PARTY  /  CO-OP", new Rect(x, y + 264f * scale, 350f * scale, 48f * scale), false, scale)) page = Page.Party;
        GUI.Label(new Rect(x - 100f * scale, y + 326f * scale, 550f * scale, 28f * scale), "One district. One purpose. Humanity moves forward.", mutedStyle);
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
            string label = RankLabels[i] + (unlocked ? "" : "   LOCKED  /  " + AOTProgression.GetGradeName(AOTProgression.GetRequiredGrade(rank)));
            if (MenuButton(label, new Rect(x, y + i * 58f * scale, 370f * scale, 47f * scale), selectedRank == rank, scale, unlocked))
                selectedRank = rank;
        }

        float rx = Screen.width * 0.57f;
        GUI.Label(new Rect(rx, y - 42f * scale, 400f * scale, 36f * scale), "OPERATION BRIEF", headingStyle);
        DrawCard(new Rect(rx, y, Screen.width * 0.27f, Screen.height * 0.44f));
        GUI.Label(new Rect(rx + 24f * scale, y + 20f * scale, 430f * scale, 44f * scale), "SHIGANSHINA DISTRICT", headingStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 70f * scale, 430f * scale, 36f * scale), "CLASS  /  " + RankLabels[(int)selectedRank], bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 111f * scale, 430f * scale, 36f * scale), "TITANS  /  " + AOTProgression.GetTitanCount(selectedRank), bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 152f * scale, 430f * scale, 36f * scale), "MAX REWARD  /  " + AOTProgression.GetMaximumReward(selectedRank) + " credits", bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 193f * scale, 430f * scale, 36f * scale), "RESUPPLY  /  " + AOTProgression.GetSupplyCount(selectedRank), bodyStyle);
        GUI.Label(new Rect(rx + 24f * scale, y + 234f * scale, 450f * scale, 54f * scale),
            "REQUIRED GEAR  /  " + AOTProgression.GetGradeName(AOTProgression.GetRequiredGrade(selectedRank)), mutedStyle);
        AOTMultiplayer.DrawMissionPartyHint(scale,
            new Rect(rx, y + 275f * scale, Screen.width * 0.34f, 34f * scale));
        bool canDeploy = AOTProgression.IsMissionUnlocked(selectedRank) &&
                         (!AOTMultiplayer.IsConnected || AOTMultiplayer.IsHost);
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
        if (MenuButton("BACK", new Rect(x, y + 345f * scale, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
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
        GUI.Label(new Rect(x + 35f * scale, y + 119f * scale, 600f * scale, 36f * scale), "GEAR CLASS  /  " + AOTProgression.OverallGradeName, headingStyle);
        GUI.Label(new Rect(x + 35f * scale, y + 165f * scale, 600f * scale, 36f * scale), "CREDITS  /  " + AOTProgression.Currency, bodyStyle);
        GUI.Label(new Rect(x + 35f * scale, y + 211f * scale, 650f * scale, 60f * scale),
            "The four equipment attributes share one grade ladder. Overall rank follows the lowest attribute.", mutedStyle);
        if (MenuButton("BACK", new Rect(x, y + 320f * scale, 170f * scale, 44f * scale), false, scale)) page = Page.Main;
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

        string[] rows = {
            "TOPLAM SÜRE  /  " + FormatTime(displayElapsed),
            "TAKIM TİTAN ÖLDÜRME  /  " + displayTeamKills + " / " + displayTarget,
            "TAKIM TOPLAM PUANI  /  " + displayTeamScore,
            "KAZANILAN ÖDÜL  /  " + missionReward,
            "EKİPMAN SINIFI  /  " + AOTProgression.OverallGradeName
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
            string reloadKey = Application.isMobilePlatform ? "R" : TitanKeybinds.Get(TitanKeybinds.Action.Reload).ToString();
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
