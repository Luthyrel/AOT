using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;

/// <summary>Optional friends-only Relay/NGO layer. It is dormant in solo play.</summary>
public sealed class AOTMultiplayer : MonoBehaviour
{
    public const int PartyCapacity = 4;
    static AOTMultiplayer instance;

    NetworkManager networkManager;
    UnityTransport transport;
    string joinCode = string.Empty;
    string joinDraft = string.Empty;
    string status = "Create a party or enter your friend's code.";
    bool busy;
    bool disconnectHandling;
    bool rosterVisible;
    bool partyMissionSpawnPending;
    bool partyMissionSpawnApplied;
    int sharedTitanKills;

    public static AOTMultiplayer Instance => instance;
    public static bool IsConnected => instance != null && instance.networkManager != null &&
                                      instance.networkManager.IsListening && instance.networkManager.IsClient;
    public static bool IsHost => IsConnected && instance.networkManager.IsHost;
    public static string PingStatus
    {
        get
        {
            if (!IsConnected) return string.Empty;

            NetworkManager manager = instance.networkManager;
            NetworkTransport networkTransport = manager.NetworkConfig != null
                ? manager.NetworkConfig.NetworkTransport : null;
            if (networkTransport == null) return "PING: CONNECTED";

            ulong totalRtt = 0;
            int measuredPeers = 0;
            if (manager.IsHost)
            {
                foreach (NetworkClient client in manager.ConnectedClientsList)
                {
                    if (client.ClientId == manager.LocalClientId) continue;
                    ulong rtt = networkTransport.GetCurrentRtt(client.ClientId);
                    if (rtt == 0) continue;
                    totalRtt += rtt;
                    measuredPeers++;
                }
                if (measuredPeers == 0) return manager.ConnectedClientsList.Count > 1
                    ? "PING: CONNECTED" : "PING: WAITING FOR PLAYERS";
            }
            else
            {
                ulong rtt = networkTransport.GetCurrentRtt(NetworkManager.ServerClientId);
                if (rtt == 0) return "PING: CONNECTED";
                totalRtt = rtt;
                measuredPeers = 1;
            }

            return "PING: " + (totalRtt / (ulong)measuredPeers) + " ms";
        }
    }
    public static string JoinCode => instance != null ? instance.joinCode : string.Empty;
    public static string Status => instance != null ? instance.status : string.Empty;
    public static bool IsBusy => instance != null && instance.busy;
    public static int SharedTitanKills => instance != null ? instance.sharedTitanKills : 0;
    public static TitanPlayerController LocalPlayer
    {
        get
        {
            NetworkManager manager = NetworkManager.Singleton;
            NetworkObject playerObject = manager != null && manager.IsListening && manager.LocalClient != null
                ? manager.LocalClient.PlayerObject : null;
            return playerObject != null ? playerObject.GetComponent<TitanPlayerController>() : null;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Bootstrap()
    {
        if (instance != null) return;
        new GameObject("AOT Multiplayer").AddComponent<AOTMultiplayer>();
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    void OnDestroy()
    {
        if (networkManager != null)
        {
            if (networkManager.SceneManager != null)
                networkManager.SceneManager.OnLoadEventCompleted -= OnNetworkLoadEventCompleted;
            networkManager.OnClientDisconnectCallback -= OnClientDisconnected;
            networkManager.OnClientConnectedCallback -= OnClientConnected;
            networkManager.OnTransportFailure -= OnTransportFailure;
        }
        if (instance == this) instance = null;
    }

    public static void DrawPartyMenu(float scale)
    {
        if (instance == null) return;
        instance.DrawPartyMenuInternal(scale);
    }

    void DrawPartyMenuInternal(float scale)
    {
        float width = Mathf.Min(Screen.width * 0.72f, 840f * scale);
        float x = (Screen.width - width) * 0.5f;
        float y = Screen.height * 0.2f;
        GUI.Box(new Rect(x, y, width, Screen.height * 0.58f), GUIContent.none);
        GUI.Label(new Rect(x + 24f * scale, y + 18f * scale, width - 48f * scale, 36f * scale),
            "FRIEND PARTY  /  RELAY", GUI.skin.label);
        GUI.Label(new Rect(x + 24f * scale, y + 58f * scale, width - 48f * scale, 54f * scale),
            status, GUI.skin.label);

        if (!IsConnected)
        {
            if (GUI.Button(new Rect(x + 24f * scale, y + 120f * scale, 220f * scale, 44f * scale),
                    busy ? "CREATING…" : "CREATE PARTY") && !busy)
                CreatePartyAsync();

            joinDraft = GUI.TextField(new Rect(x + 24f * scale, y + 180f * scale, 240f * scale, 38f * scale),
                joinDraft ?? string.Empty, 12).ToUpperInvariant();
            if (GUI.Button(new Rect(x + 274f * scale, y + 180f * scale, 180f * scale, 38f * scale),
                    busy ? "JOINING…" : "JOIN PARTY") && !busy)
                JoinPartyAsync(joinDraft);
            GUI.Label(new Rect(x + 24f * scale, y + 226f * scale, width - 48f * scale, 40f * scale),
                "The party host shares the short code. Up to four players, including the host.", GUI.skin.label);
        }
        else
        {
            GUI.Label(new Rect(x + 24f * scale, y + 120f * scale, 400f * scale, 40f * scale),
                IsHost ? "INVITE CODE  /  " + joinCode : "JOINED PARTY  /  " + joinCode, GUI.skin.label);
            DrawRoster(x + 24f * scale, y + 170f * scale, width - 48f * scale, 190f * scale, false);
            if (GUI.Button(new Rect(x + 24f * scale, y + 380f * scale, 180f * scale, 40f * scale), "LEAVE PARTY"))
                LeavePartyAsync();
            GUI.Label(new Rect(x + 220f * scale, y + 380f * scale, width - 244f * scale, 50f * scale),
                IsHost ? "Choose a mission, then the party leader presses Deploy." : "Waiting for the party leader to deploy…",
                GUI.skin.label);
        }

        if (GUI.Button(new Rect(x + 24f * scale, Screen.height * 0.82f, 160f * scale, 40f * scale), "BACK"))
            AOTGameRuntime.SetMenuPageToMain();
    }

    public static void DrawMissionPartyHint(float scale, Rect rect)
    {
        if (!IsConnected) return;
        string hint = IsHost ? "PARTY READY  /  YOUR DEPLOY STARTS THE MISSION" : "WAITING FOR PARTY LEADER TO START";
        GUI.Label(rect, hint, GUI.skin.label);
    }

    public static bool IsRosterVisible => instance != null && instance.rosterVisible;

    public static bool AreAllConnectedPlayersDead()
    {
        if (!IsConnected || instance.networkManager == null || !instance.networkManager.IsListening)
            return false;
        IReadOnlyList<ulong> connected = instance.networkManager.ConnectedClientsIds;
        if (connected.Count == 0)
            return false;
        int checkedPlayers = 0;
        for (int i = 0; i < connected.Count; i++)
        {
            if (!instance.networkManager.ConnectedClients.TryGetValue(connected[i], out NetworkClient client) ||
                client.PlayerObject == null) continue;
            AOTNetworkPlayer player = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (player == null) continue;
            checkedPlayers++;
            if (!player.Dead.Value)
                return false;
        }
        return checkedPlayers > 0;
    }

    void Update()
    {
        if ((!IsConnected && !AOTProgression.MissionActive) || TitanPauseMenu.IsLocalPaused || AOTGameRuntime.IsMenuOpen)
        {
            rosterVisible = false;
            return;
        }
        rosterVisible = Input.GetKey(KeyCode.Tab);
    }

    void OnGUI()
    {
        if (AOTGameRuntime.IsMenuOpen)
            return;
        if (!IsConnected)
        {
            if (rosterVisible && AOTProgression.MissionActive && !TitanPauseMenu.IsLocalPaused)
                DrawSoloTabScoreboard();
            return;
        }
        if (!rosterVisible)
        {
            DrawTeammateMarkers();
            return;
        }
        if (TitanPauseMenu.IsLocalPaused)
            return;
        DrawTabScoreboard();
    }

    static readonly Color[] TeammateColors =
    {
        new Color(0.28f, 0.85f, 0.96f, 1f), // Cyan
        new Color(0.36f, 0.92f, 0.56f, 1f), // Emerald
        new Color(0.76f, 0.58f, 1.00f, 1f), // Lavender
        new Color(1.00f, 0.60f, 0.42f, 1f), // Coral
    };

    void DrawTeammateMarkers()
    {
        if (networkManager == null || !networkManager.IsListening)
            return;

        Camera cam = null;
        TitanPlayerController localPlayer = LocalPlayer;
        if (localPlayer != null)
            cam = localPlayer.GetComponentInChildren<Camera>(true);
        if (cam == null || !cam.enabled)
            cam = Camera.main;
        if (cam == null)
            return;

        Vector3 localOrigin = localPlayer != null ? localPlayer.transform.position : cam.transform.position;
        IReadOnlyList<ulong> connected = networkManager.ConnectedClientsIds;

        GUIStyle nameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        GUIStyle distStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 10,
            alignment = TextAnchor.MiddleCenter
        };

        float margin = 36f;
        float cx = Screen.width * 0.5f;
        float cy = Screen.height * 0.5f;

        for (int i = 0; i < connected.Count; i++)
        {
            ulong clientId = connected[i];
            if (clientId == networkManager.LocalClientId)
                continue;
            if (!networkManager.ConnectedClients.TryGetValue(clientId, out NetworkClient client) ||
                client.PlayerObject == null)
                continue;

            AOTNetworkPlayer teammate = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (teammate == null || !teammate.IsSpawned)
                continue;

            Vector3 worldPos = teammate.transform.position + Vector3.up * 2.15f;
            float dist = Vector3.Distance(localOrigin, teammate.transform.position);
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            bool behind = sp.z < 0.01f;

            float sx = sp.x;
            float sy = Screen.height - sp.y;
            if (behind)
            {
                sx = Screen.width - sx;
                sy = Screen.height - sy;
            }

            bool offScreen = behind || sx < margin || sx > Screen.width - margin || sy < margin || sy > Screen.height - margin;
            if (offScreen)
            {
                Vector2 dir = new Vector2(sx - cx, sy - cy);
                if (dir.sqrMagnitude < 0.001f)
                    dir = Vector2.down;
                dir.Normalize();

                float maxX = cx - margin;
                float maxY = cy - margin;
                float tx = Mathf.Abs(dir.x) > 0.001f ? maxX / Mathf.Abs(dir.x) : float.MaxValue;
                float ty = Mathf.Abs(dir.y) > 0.001f ? maxY / Mathf.Abs(dir.y) : float.MaxValue;
                float t = Mathf.Min(tx, ty);
                sx = cx + dir.x * t;
                sy = cy + dir.y * t;
            }

            Color markerColor = teammate.Dead.Value
                ? new Color(0.92f, 0.30f, 0.28f, 1f)
                : (teammate.Downed.Value
                    ? new Color(0.96f, 0.68f, 0.24f, 1f)
                    : TeammateColors[i % TeammateColors.Length]);

            string labelName = string.IsNullOrEmpty(teammate.DisplayName) ? "Scout" : teammate.DisplayName;
            if (labelName.Length > 14) labelName = labelName.Substring(0, 14);
            string suffix = teammate.Dead.Value ? " [ÖLÜ]" : (teammate.Downed.Value ? " [BAYGIN]" : string.Empty);

            AOTFamilyDefinition famDef = AOTFamilySystem.GetDefinition((AOTFamilyId)teammate.SelectedFamily.Value);
            string plainLabel = labelName + (famDef != null ? " | " + famDef.UpperName : string.Empty) + suffix;
            string richLabel = labelName;
            if (famDef != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(AOTFamilySystem.GetTierColor(famDef.Tier));
                richLabel += " <color=#B0BEC5>|</color> <color=#" + hex + ">" + famDef.UpperName + "</color>";
            }
            richLabel += suffix;

            float dotSize = offScreen ? 10f : 8f;
            // Subtle dark outline so markers remain readable against sky or dark roofs.
            GUI.color = new Color(0f, 0f, 0f, 0.85f);
            GUI.DrawTexture(new Rect(sx - dotSize * 0.5f - 1f, sy - dotSize * 0.5f - 1f, dotSize + 2f, dotSize + 2f), Texture2D.whiteTexture);
            GUI.color = markerColor;
            GUI.DrawTexture(new Rect(sx - dotSize * 0.5f, sy - dotSize * 0.5f, dotSize, dotSize), Texture2D.whiteTexture);

            nameStyle.richText = false;
            nameStyle.normal.textColor = new Color(0f, 0f, 0f, 0.78f);
            GUI.color = Color.white;
            GUI.Label(new Rect(sx - 109f, sy - 23f, 220f, 16f), plainLabel, nameStyle);
            nameStyle.richText = true;
            nameStyle.normal.textColor = markerColor;
            GUI.Label(new Rect(sx - 110f, sy - 24f, 220f, 16f), richLabel, nameStyle);

            distStyle.normal.textColor = new Color(0.92f, 0.94f, 0.96f, 0.92f);
            GUI.color = new Color(0f, 0f, 0f, 0.68f);
            GUI.Label(new Rect(sx - 35f, sy + 7f, 70f, 14f), Mathf.RoundToInt(dist) + " m", distStyle);
            GUI.color = Color.white;
            GUI.Label(new Rect(sx - 36f, sy + 6f, 72f, 14f), Mathf.RoundToInt(dist) + " m", distStyle);
        }

        GUI.color = Color.white;
    }

    void DrawSoloTabScoreboard()
    {
        float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1600f, Screen.height / 900f), 0.7f, 1.15f);
        float width = Mathf.Clamp(900f * scale, 560f, Screen.width * 0.90f);
        float headerHeight = 56f * scale;
        float colHeaderHeight = 32f * scale;
        float rowHeight = 46f * scale;
        float footerPadding = 16f * scale;
        float height = headerHeight + colHeaderHeight + rowHeight + footerPadding;

        float x = (Screen.width - width) * 0.5f;
        float y = (Screen.height - height) * 0.5f;

        GUI.color = new Color(0.80f, 0.85f, 0.90f, 0.28f);
        GUI.DrawTexture(new Rect(x - 1f, y - 1f, width + 2f, height + 2f), Texture2D.whiteTexture);
        GUI.color = new Color(0.045f, 0.058f, 0.075f, 0.58f);
        GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        GUI.color = new Color(0.82f, 0.87f, 0.92f, 0.55f);
        GUI.DrawTexture(new Rect(x, y, width, 2f * scale), Texture2D.whiteTexture);

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(18f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        titleStyle.normal.textColor = new Color(0.95f, 0.95f, 0.92f, 1f);

        GUIStyle countStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(14f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        countStyle.normal.textColor = new Color(0.78f, 0.84f, 0.90f, 1f);

        GUI.color = Color.white;
        float pad = 22f * scale;
        GUI.Label(new Rect(x + pad, y + 10f * scale, width * 0.65f, 36f * scale), "OYUNCU BİLGİSİ", titleStyle);
        GUI.Label(new Rect(x + width * 0.65f, y + 10f * scale, width * 0.35f - pad, 36f * scale), "SOLO", countStyle);

        float colY = y + headerHeight;
        GUI.color = new Color(1f, 1f, 1f, 0.10f);
        GUI.DrawTexture(new Rect(x + pad, colY, width - pad * 2f, 1f), Texture2D.whiteTexture);

        float nameX = x + pad;
        float nameW = width * 0.50f;
        float statusX = nameX + nameW;
        float statusW = width * 0.18f;
        float killsX = statusX + statusW;
        float killsW = width * 0.14f;
        float pingX = killsX + killsW;
        float pingW = (x + width - pad) - pingX;

        GUIStyle colStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(11f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        colStyle.normal.textColor = new Color(0.62f, 0.68f, 0.72f, 1f);
        GUIStyle colCenterStyle = new GUIStyle(colStyle) { alignment = TextAnchor.MiddleCenter };
        GUIStyle colRightStyle = new GUIStyle(colStyle) { alignment = TextAnchor.MiddleRight };

        GUI.color = Color.white;
        GUI.Label(new Rect(nameX, colY + 4f * scale, nameW, colHeaderHeight - 4f * scale), "OYUNCU", colStyle);
        GUI.Label(new Rect(statusX, colY + 4f * scale, statusW, colHeaderHeight - 4f * scale), "DURUM", colCenterStyle);
        GUI.Label(new Rect(killsX, colY + 4f * scale, killsW, colHeaderHeight - 4f * scale), "LEŞ", colCenterStyle);
        GUI.Label(new Rect(pingX, colY + 4f * scale, pingW, colHeaderHeight - 4f * scale), "MOD", colRightStyle);

        float ry = colY + colHeaderHeight;
        GUI.color = new Color(1f, 1f, 1f, 0.09f);
        GUI.DrawTexture(new Rect(x + pad * 0.6f, ry + 2f * scale, width - pad * 1.2f, rowHeight - 4f * scale), Texture2D.whiteTexture);
        GUI.color = Color.white;

        string displayName = AOTCloudProfileService.Instance != null && !string.IsNullOrWhiteSpace(AOTCloudProfileService.Instance.Nickname)
            ? AOTCloudProfileService.Instance.Nickname.Trim()
            : PlayerPrefs.GetString("AOT_OnlineNickname", "Scout");
        if (string.IsNullOrWhiteSpace(displayName)) displayName = "Scout";
        string richName = displayName;
        AOTFamilyDefinition famDef = AOTFamilySystem.GetDefinition(AOTFamilySystem.SelectedFamily);
        if (famDef != null)
        {
            string hex = ColorUtility.ToHtmlStringRGB(AOTFamilySystem.GetTierColor(famDef.Tier));
            richName += $"  <color=#8C99A6>|</color>  <color=#{hex}>{famDef.UpperName}</color>";
        }

        GUIStyle rowNameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(15f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft,
            richText = true
        };
        rowNameStyle.normal.textColor = Color.white;
        GUI.Label(new Rect(nameX, ry, nameW, rowHeight), richName, rowNameStyle);

        TitanPlayerController localPlayer = LocalPlayer;
        bool isDead = localPlayer != null && localPlayer.isDead;
        GUIStyle rowCenterStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(13f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        rowCenterStyle.normal.textColor = isDead ? new Color(0.92f, 0.30f, 0.28f, 1f) : new Color(0.32f, 0.86f, 0.48f, 1f);
        GUI.Label(new Rect(statusX, ry, statusW, rowHeight), isDead ? "ÖLÜ" : "CANLI", rowCenterStyle);

        rowCenterStyle.normal.textColor = Color.white;
        GUI.Label(new Rect(killsX, ry, killsW, rowHeight), AOTProgression.MissionPersonalTitanKills.ToString(), rowCenterStyle);

        GUIStyle rowRightStyle = new GUIStyle(rowCenterStyle) { alignment = TextAnchor.MiddleRight };
        rowRightStyle.normal.textColor = new Color(0.75f, 0.80f, 0.85f, 1f);
        GUI.Label(new Rect(pingX, ry, pingW, rowHeight), "SOLO", rowRightStyle);
        GUI.color = Color.white;
    }

    void DrawTabScoreboard()
    {
        if (networkManager == null || !networkManager.IsListening)
            return;

        IReadOnlyList<ulong> connected = networkManager.ConnectedClientsIds;
        List<NetworkClient> activeClients = new List<NetworkClient>(PartyCapacity);
        for (int i = 0; i < connected.Count && activeClients.Count < PartyCapacity; i++)
        {
            if (!networkManager.ConnectedClients.TryGetValue(connected[i], out NetworkClient client) ||
                client.PlayerObject == null) continue;
            if (client.PlayerObject.GetComponent<AOTNetworkPlayer>() == null) continue;
            activeClients.Add(client);
        }

        float scale = Mathf.Clamp(Mathf.Min(Screen.width / 1600f, Screen.height / 900f), 0.7f, 1.15f);
        float width = Mathf.Clamp(900f * scale, 560f, Screen.width * 0.90f);
        float headerHeight = 56f * scale;
        float colHeaderHeight = 32f * scale;
        float rowHeight = 46f * scale;
        float footerPadding = 16f * scale;
        int rowCount = Mathf.Max(1, activeClients.Count);
        float height = headerHeight + colHeaderHeight + rowCount * rowHeight + footerPadding;

        float x = (Screen.width - width) * 0.5f;
        float y = (Screen.height - height) * 0.5f;

        // Subtle outer border and dark translucent background
        GUI.color = new Color(0.80f, 0.85f, 0.90f, 0.28f);
        GUI.DrawTexture(new Rect(x - 1f, y - 1f, width + 2f, height + 2f), Texture2D.whiteTexture);
        GUI.color = new Color(0.045f, 0.058f, 0.075f, 0.58f);
        GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);

        // Top accent bar
        GUI.color = new Color(0.82f, 0.87f, 0.92f, 0.55f);
        GUI.DrawTexture(new Rect(x, y, width, 2f * scale), Texture2D.whiteTexture);

        GUIStyle titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(18f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        titleStyle.normal.textColor = new Color(0.95f, 0.95f, 0.92f, 1f);

        GUIStyle countStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(14f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleRight
        };
        countStyle.normal.textColor = new Color(0.78f, 0.84f, 0.90f, 1f);

        GUI.color = Color.white;
        float pad = 22f * scale;
        GUI.Label(new Rect(x + pad, y + 10f * scale, width * 0.65f, 36f * scale), "TAKIM OYUNCULARI", titleStyle);
        GUI.Label(new Rect(x + width * 0.65f, y + 10f * scale, width * 0.35f - pad, 36f * scale),
            activeClients.Count + " / " + PartyCapacity + " OYUNCU", countStyle);

        // Divider under header
        float colY = y + headerHeight;
        GUI.color = new Color(1f, 1f, 1f, 0.10f);
        GUI.DrawTexture(new Rect(x + pad, colY, width - pad * 2f, 1f), Texture2D.whiteTexture);

        // Column widths
        float nameX = x + pad;
        float nameW = width * 0.50f;
        float statusX = nameX + nameW;
        float statusW = width * 0.18f;
        float killsX = statusX + statusW;
        float killsW = width * 0.14f;
        float pingX = killsX + killsW;
        float pingW = (x + width - pad) - pingX;

        GUIStyle colStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(11f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        colStyle.normal.textColor = new Color(0.62f, 0.68f, 0.72f, 1f);
        GUIStyle colCenterStyle = new GUIStyle(colStyle) { alignment = TextAnchor.MiddleCenter };
        GUIStyle colRightStyle = new GUIStyle(colStyle) { alignment = TextAnchor.MiddleRight };

        GUI.color = Color.white;
        GUI.Label(new Rect(nameX, colY + 4f * scale, nameW, colHeaderHeight - 4f * scale), "OYUNCU", colStyle);
        GUI.Label(new Rect(statusX, colY + 4f * scale, statusW, colHeaderHeight - 4f * scale), "DURUM", colCenterStyle);
        GUI.Label(new Rect(killsX, colY + 4f * scale, killsW, colHeaderHeight - 4f * scale), "LEŞ", colCenterStyle);
        GUI.Label(new Rect(pingX, colY + 4f * scale, pingW, colHeaderHeight - 4f * scale), "PING", colRightStyle);

        GUIStyle rowNameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(15f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleLeft
        };
        GUIStyle rowCenterStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(13f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        GUIStyle rowRightStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(13f * scale),
            alignment = TextAnchor.MiddleRight
        };
        GUIStyle badgeStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = Mathf.RoundToInt(10f * scale),
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };

        NetworkTransport networkTransport = networkManager.NetworkConfig != null
            ? networkManager.NetworkConfig.NetworkTransport : null;
        float rowsStartY = colY + colHeaderHeight;

        if (activeClients.Count == 0)
        {
            rowCenterStyle.normal.textColor = new Color(0.65f, 0.70f, 0.75f, 1f);
            GUI.Label(new Rect(x + pad, rowsStartY, width - pad * 2f, rowHeight), "Bağlı oyuncu yok.", rowCenterStyle);
            GUI.color = Color.white;
            return;
        }

        for (int i = 0; i < activeClients.Count; i++)
        {
            NetworkClient client = activeClients[i];
            AOTNetworkPlayer player = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (player == null) continue;

            float ry = rowsStartY + i * rowHeight;
            bool isHostPlayer = client.ClientId == NetworkManager.ServerClientId;
            bool isLocal = client.ClientId == networkManager.LocalClientId;

            // Row background (alternating + subtle highlight for local player)
            GUI.color = isLocal
                ? new Color(1f, 1f, 1f, 0.09f)
                : (i % 2 == 0 ? new Color(1f, 1f, 1f, 0.04f) : new Color(0f, 0f, 0f, 0.14f));
            GUI.DrawTexture(new Rect(x + pad * 0.6f, ry + 2f * scale, width - pad * 1.2f, rowHeight - 4f * scale), Texture2D.whiteTexture);

            string displayName = string.IsNullOrEmpty(player.DisplayName) ? "Bağlanıyor…" : player.DisplayName;
            string richName = displayName;
            AOTFamilyDefinition famDef = AOTFamilySystem.GetDefinition((AOTFamilyId)player.SelectedFamily.Value);
            if (famDef != null)
            {
                string hex = ColorUtility.ToHtmlStringRGB(AOTFamilySystem.GetTierColor(famDef.Tier));
                richName += $"  <color=#8C99A6>|</color>  <color=#{hex}>{famDef.UpperName}</color>";
            }
            rowNameStyle.richText = true;
            rowNameStyle.normal.textColor = Color.white;
            GUI.color = Color.white;
            float nameLabelW = isHostPlayer ? nameW - 62f * scale : nameW;
            GUI.Label(new Rect(nameX, ry, nameLabelW, rowHeight), richName, rowNameStyle);

            if (isHostPlayer)
            {
                float bw = 52f * scale;
                float bh = 20f * scale;
                float bx = nameX + Mathf.Min(nameLabelW, nameW - bw - 8f * scale);
                float by = ry + (rowHeight - bh) * 0.5f;
                GUI.color = new Color(0.88f, 0.68f, 0.30f, 0.92f);
                GUI.DrawTexture(new Rect(bx, by, bw, bh), Texture2D.whiteTexture);
                GUI.color = Color.white;
                badgeStyle.normal.textColor = new Color(0.08f, 0.06f, 0.03f, 1f);
                GUI.Label(new Rect(bx, by, bw, bh), "HOST", badgeStyle);
            }

            string statusText;
            Color statusColor;
            if (player.Dead.Value)
            {
                statusText = "ÖLÜ";
                statusColor = new Color(0.92f, 0.30f, 0.28f, 1f);
            }
            else if (player.Downed.Value)
            {
                statusText = "BAYGIN";
                statusColor = new Color(0.96f, 0.68f, 0.24f, 1f);
            }
            else
            {
                statusText = "CANLI";
                statusColor = new Color(0.32f, 0.86f, 0.48f, 1f);
            }
            rowCenterStyle.normal.textColor = statusColor;
            GUI.Label(new Rect(statusX, ry, statusW, rowHeight), statusText, rowCenterStyle);

            rowCenterStyle.normal.textColor = Color.white;
            GUI.Label(new Rect(killsX, ry, killsW, rowHeight), player.MissionKills.Value.ToString(), rowCenterStyle);

            string pingText = "—";
            Color pingColor = new Color(0.72f, 0.76f, 0.80f, 1f);
            if (networkTransport != null)
            {
                if (networkManager.IsHost && !isHostPlayer)
                {
                    ulong rtt = networkTransport.GetCurrentRtt(client.ClientId);
                    if (rtt > 0)
                    {
                        pingText = rtt + " ms";
                        pingColor = rtt < 80 ? new Color(0.32f, 0.86f, 0.48f, 1f)
                            : (rtt < 160 ? new Color(0.96f, 0.74f, 0.26f, 1f) : new Color(0.92f, 0.30f, 0.28f, 1f));
                    }
                }
                else if (!networkManager.IsHost && isLocal)
                {
                    ulong rtt = networkTransport.GetCurrentRtt(NetworkManager.ServerClientId);
                    if (rtt > 0)
                    {
                        pingText = rtt + " ms";
                        pingColor = rtt < 80 ? new Color(0.32f, 0.86f, 0.48f, 1f)
                            : (rtt < 160 ? new Color(0.96f, 0.74f, 0.26f, 1f) : new Color(0.92f, 0.30f, 0.28f, 1f));
                    }
                }
            }
            rowRightStyle.normal.textColor = pingColor;
            GUI.Label(new Rect(pingX, ry, pingW, rowHeight), pingText, rowRightStyle);
        }

        GUI.color = Color.white;
    }

    void DrawRoster(float x, float y, float width, float height, bool rowsOnly)
    {
        if (networkManager == null || !networkManager.IsListening)
        {
            if (!rowsOnly) GUI.Label(new Rect(x, y, width, 30f), "No connected scouts yet.", GUI.skin.label);
            return;
        }

        IReadOnlyList<ulong> connected = networkManager.ConnectedClientsIds;
        int displayed = 0;
        for (int i = 0; i < connected.Count && displayed < PartyCapacity; i++)
        {
            if (!networkManager.ConnectedClients.TryGetValue(connected[i], out NetworkClient client) ||
                client.PlayerObject == null) continue;
            AOTNetworkPlayer player = client.PlayerObject.GetComponent<AOTNetworkPlayer>();
            if (player == null) continue;
            string name = string.IsNullOrEmpty(player.DisplayName) ? "Joining…" : player.DisplayName;
            string line = name + "     " + player.MissionKills.Value + " kills     " +
                          player.LastDeathStreak.Value + " last streak";
            GUI.Label(new Rect(x, y + displayed * 36f, width, 32f), line, GUI.skin.label);
            displayed++;
        }
        if (displayed == 0 && !rowsOnly) GUI.Label(new Rect(x, y, width, 30f), "Waiting for scouts…", GUI.skin.label);
    }

    async void CreatePartyAsync()
    {
        if (busy) return;
        busy = true;
        status = "Connecting to Unity Relay…";
        try
        {
            await EnsureServicesAsync();
            EnsureNetworkManager();
            Allocation allocation = await RelayService.Instance.CreateAllocationAsync(PartyCapacity - 1);
            joinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
            transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
            if (!networkManager.StartHost()) throw new InvalidOperationException("NGO could not start the host.");
            status = "Party is live. Share this invite code with friends.";
            SuppressScenePlayerCopies();
            AOTGameRuntime.RefreshRuntimeReferences();
        }
        catch (Exception e)
        {
            joinCode = string.Empty;
            status = "Party could not be created: " + FriendlyError(e);
            Debug.LogWarning("AOT party create failed: " + e);
        }
        finally { busy = false; }
    }

    async void JoinPartyAsync(string code)
    {
        if (busy) return;
        string cleanCode = (code ?? string.Empty).Trim().ToUpperInvariant();
        if (cleanCode.Length < 4 || cleanCode.Length > 12)
        {
            status = "Enter a valid invite code.";
            return;
        }

        busy = true;
        status = "Joining party…";
        try
        {
            await EnsureServicesAsync();
            EnsureNetworkManager();
            JoinAllocation allocation = await RelayService.Instance.JoinAllocationAsync(cleanCode);
            transport.SetRelayServerData(AllocationUtils.ToRelayServerData(allocation, "dtls"));
            if (!networkManager.StartClient()) throw new InvalidOperationException("NGO could not start the client.");
            joinCode = cleanCode;
            status = "Connecting to party host…";
            SuppressScenePlayerCopies();
            AOTGameRuntime.RefreshRuntimeReferences();
        }
        catch (Exception e)
        {
            status = "Could not join that party: " + FriendlyError(e);
            Debug.LogWarning("AOT party join failed: " + e);
        }
        finally { busy = false; }
    }

    async Task EnsureServicesAsync()
    {
        await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    void EnsureNetworkManager()
    {
        if (networkManager != null) return;
        GameObject playerPrefab = Resources.Load<GameObject>("AOTNetworkPlayer");
        GameObject titanPrefab = Resources.Load<GameObject>("AOTBasicTitan");
        if (playerPrefab == null || playerPrefab.GetComponent<NetworkObject>() == null)
            throw new InvalidOperationException("AOTNetworkPlayer prefab or its NetworkObject is missing.");
        if (titanPrefab == null || titanPrefab.GetComponent<NetworkObject>() == null)
            throw new InvalidOperationException("AOTBasicTitan prefab or its NetworkObject is missing.");

        GameObject managerObject = new GameObject("AOT Network Manager");
        DontDestroyOnLoad(managerObject);
        networkManager = managerObject.AddComponent<NetworkManager>();
        // NetworkManager is created at runtime, so no serialized NetworkConfig exists yet.
        networkManager.NetworkConfig = new NetworkConfig();
        transport = managerObject.AddComponent<UnityTransport>();
        networkManager.NetworkConfig.NetworkTransport = transport;
        networkManager.NetworkConfig.PlayerPrefab = playerPrefab;
        networkManager.NetworkConfig.EnableSceneManagement = true;
        networkManager.NetworkConfig.ConnectionApproval = true;
        networkManager.ConnectionApprovalCallback = ApproveConnection;
        networkManager.AddNetworkPrefab(titanPrefab);
        networkManager.OnClientDisconnectCallback += OnClientDisconnected;
        networkManager.OnClientConnectedCallback += OnClientConnected;
        networkManager.OnTransportFailure += OnTransportFailure;
    }

    void ApproveConnection(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        int existing = networkManager != null ? networkManager.ConnectedClientsIds.Count : 1;
        response.Approved = existing < PartyCapacity;
        response.CreatePlayerObject = response.Approved;
        response.Position = new Vector3(existing * 1.4f, 1.05f, -50f);
        response.Rotation = Quaternion.identity;
        response.Pending = false;
    }

    public static void BeginPartyMissionSpawn()
    {
        if (!IsHost || instance == null) return;

        // NGO creates SceneManager as StartHost initializes; register only after
        // that point and keep the subscription idempotent across later missions.
        if (instance.networkManager.SceneManager != null)
        {
            instance.networkManager.SceneManager.OnLoadEventCompleted -= instance.OnNetworkLoadEventCompleted;
            instance.networkManager.SceneManager.OnLoadEventCompleted += instance.OnNetworkLoadEventCompleted;
        }
        instance.partyMissionSpawnPending = true;
        instance.partyMissionSpawnApplied = false;
        foreach (NetworkClient client in instance.networkManager.ConnectedClientsList)
        {
            if (client.PlayerObject != null && client.PlayerObject.TryGetComponent(out AOTNetworkPlayer player))
                player.LockForMissionSpawnClientRpc();
        }
    }

    void OnNetworkLoadEventCompleted(string sceneName,
        UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
        List<ulong> clientsCompleted, List<ulong> clientsTimedOut)
    {
        if (networkManager == null || !networkManager.IsServer || !partyMissionSpawnPending ||
            partyMissionSpawnApplied || sceneName != "ShiganshinaDistrict")
            return;

        // The server assigns deterministic, separated positions once, after the
        // synchronized district load has completed for the party.
        partyMissionSpawnApplied = true;
        partyMissionSpawnPending = false;
        List<NetworkClient> clients = new List<NetworkClient>(networkManager.ConnectedClientsList);
        clients.Sort((a, b) => a.ClientId.CompareTo(b.ClientId));

        int spawnIndex = 0;
        foreach (NetworkClient client in clients)
        {
            if (client.PlayerObject == null || !client.PlayerObject.TryGetComponent(out AOTNetworkPlayer player))
                continue;

            Vector3 spawnPosition = new Vector3(spawnIndex * 1.4f, 1.05f, -50f);
            player.ApplyMissionSpawnClientRpc(spawnPosition, Quaternion.identity);
            spawnIndex++;
        }
    }

    void OnClientConnected(ulong clientId)
    {
        if (networkManager != null && clientId == networkManager.LocalClientId)
        {
            status = "Connected. The party is ready.";
            SuppressScenePlayerCopies();
            AOTGameRuntime.RefreshRuntimeReferences();
        }
    }

    bool leaveInitiatedByLocalClient;
    string disconnectNotice = string.Empty;
    public static string DisconnectNotice => instance != null ? instance.disconnectNotice : string.Empty;
    public static void ClearDisconnectNotice()
    {
        if (instance != null) instance.disconnectNotice = string.Empty;
    }

    void OnTransportFailure()
    {
        if (networkManager == null || disconnectHandling) return;
        OnClientDisconnected(networkManager.LocalClientId);
    }

    public static void LeavePartyFromPause()
    {
        if (instance != null)
            instance.LeavePartyAsync();
    }

    async void OnClientDisconnected(ulong clientId)
    {
        if (networkManager == null) return;

        bool isHostDroppedOnClient = !networkManager.IsHost && clientId == NetworkManager.ServerClientId;
        bool isLocalClient = clientId == networkManager.LocalClientId;

        // If a remote peer left while we are still connected as Host/Client, keep playing cleanly.
        if (!isLocalClient && !isHostDroppedOnClient)
            return;

        if (disconnectHandling) return;
        disconnectHandling = true;
        rosterVisible = false;
        joinCode = string.Empty;

        bool wasManualLeave = leaveInitiatedByLocalClient;
        leaveInitiatedByLocalClient = false;
        string notice = wasManualLeave
            ? "Partiden ayrıldın."
            : "Host oyundan ayrıldı veya bağlantı kesildi.";
        status = notice;
        disconnectNotice = notice;

        try
        {
            if (networkManager != null && networkManager.IsListening && !networkManager.ShutdownInProgress)
                networkManager.Shutdown();
        }
        catch (Exception e)
        {
            Debug.LogWarning("AOT multiplayer shutdown warning: " + e.Message);
        }

        AOTProgression.CancelMission();
        AOTProgression.ClearLatestMultiplayerResults();
        await Task.Yield();
        RestoreScenePlayerCopy();
        AOTGameRuntime.HandlePartyDisconnected(notice);
        disconnectHandling = false;
        busy = false;
    }

    void SuppressScenePlayerCopies()
    {
        foreach (TitanPlayerController player in FindObjectsByType<TitanPlayerController>())
        {
            if (player == null) continue;
            NetworkObject networkObject = player.GetComponent<NetworkObject>();
            if (networkObject == null || !networkObject.IsSpawned)
                player.gameObject.SetActive(false);
        }
    }

    public static void HideScenePlayerCopies()
    {
        if (instance != null) instance.SuppressScenePlayerCopies();
    }

    async void LeavePartyAsync()
    {
        if (busy) return;
        busy = true;
        leaveInitiatedByLocalClient = true;
        disconnectHandling = true;
        rosterVisible = false;

        try
        {
            if (networkManager != null && networkManager.IsListening && !networkManager.ShutdownInProgress)
                networkManager.Shutdown();
        }
        catch (Exception e)
        {
            Debug.LogWarning("AOT multiplayer leave warning: " + e.Message);
        }

        joinCode = string.Empty;
        string notice = "Partiden ayrıldın.";
        status = notice;
        disconnectNotice = notice;
        AOTProgression.CancelMission();
        AOTProgression.ClearLatestMultiplayerResults();
        await Task.Yield();
        RestoreScenePlayerCopy();
        AOTGameRuntime.HandlePartyDisconnected(notice);
        leaveInitiatedByLocalClient = false;
        disconnectHandling = false;
        busy = false;
    }

    static void RestoreScenePlayerCopy()
    {
        TitanPlayerController[] players = FindObjectsByType<TitanPlayerController>(FindObjectsInactive.Include);
        foreach (TitanPlayerController player in players)
        {
            if (player == null || player.gameObject.name != "Player") continue;
            NetworkObject networkObject = player.GetComponent<NetworkObject>();
            if (networkObject == null || !networkObject.IsSpawned)
                player.gameObject.SetActive(true);
        }
    }

    public static bool AreAllPartyMembersEligibleForMission(AOTMissionRank rank, out string blockingMessage)
    {
        blockingMessage = string.Empty;
        if (!IsConnected || instance == null || instance.networkManager == null) return true;

        int reqGrade = AOTProgression.GetRequiredGrade(rank);
        int reqLevel = AOTSkillSystem.GetRequiredLevel(rank);
        string reqLabel = AOTProgression.GetGradeName(reqGrade) + " • LVL " + reqLevel;

        AOTNetworkPlayer local = LocalPlayer != null ? LocalPlayer.GetComponent<AOTNetworkPlayer>() : null;
        if (local != null) local.SyncLocalProgressionToServer();

        foreach (NetworkClient client in instance.networkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null || !client.PlayerObject.TryGetComponent(out AOTNetworkPlayer player)) continue;
            int grade = player.IsOwner ? AOTProgression.GetOverallGrade() : player.OverallGrade.Value;
            int level = player.IsOwner ? AOTSkillSystem.Level : player.PlayerLevel.Value;
            if (grade < reqGrade || level < reqLevel)
            {
                string playerName = string.IsNullOrWhiteSpace(player.DisplayName) ? "Oyuncu" : player.DisplayName;
                blockingMessage = playerName + " bu görev için yetersiz (" + reqLabel + " gerekli)";
                return false;
            }
        }
        return true;
    }

    public static bool StartSharedMission(AOTMissionRank rank)
    {
        if (!IsConnected) return false;
        if (!IsHost)
        {
            if (instance != null) instance.status = "Only the party leader can start the mission.";
            return true;
        }

        if (!AreAllPartyMembersEligibleForMission(rank, out string blockingMessage))
        {
            if (instance != null) instance.status = blockingMessage;
            return true;
        }

        AOTNetworkPlayer hostPlayer = LocalPlayer != null ? LocalPlayer.GetComponent<AOTNetworkPlayer>() : null;
        if (hostPlayer == null)
        {
            instance.status = "Your scout is still connecting. Try again in a moment.";
            return true;
        }
        hostPlayer.StartMissionForParty((int)rank);
        instance.status = "Mission starting for the party…";
        return true;
    }

    public static void RecordPartyTitanKilled(ulong killerClientId)
    {
        if (!IsHost || instance == null) return;
        instance.sharedTitanKills++;
        foreach (NetworkClient client in instance.networkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null || !client.PlayerObject.TryGetComponent(out AOTNetworkPlayer player)) continue;
            player.SetPartyKillsOnServer(instance.sharedTitanKills);
            if (client.ClientId == killerClientId)
                player.RecordKillOnServer();
        }
    }

    public static void ResetPartyMissionStats()
    {
        if (instance == null || !IsHost) return;
        instance.sharedTitanKills = 0;
        foreach (NetworkClient client in instance.networkManager.ConnectedClientsList)
            if (client.PlayerObject != null && client.PlayerObject.TryGetComponent(out AOTNetworkPlayer player))
            {
                player.ResetMissionScoreOnServer();
                player.SetPartyKillsOnServer(0);
            }
    }

    static string FriendlyError(Exception e)
    {
        string message = e != null ? e.Message : "Unknown service error.";
        if (message.IndexOf("project", StringComparison.OrdinalIgnoreCase) >= 0 ||
            message.IndexOf("environment", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Link this Unity project to a Unity Gaming Services project in Project Settings first.";
        return message;
    }
}
