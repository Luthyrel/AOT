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

    void Update()
    {
        if (!IsConnected) return;
        rosterVisible = Input.GetKey(KeyCode.Tab);
    }

    void OnGUI()
    {
        if (!rosterVisible || !IsConnected) return;
        float width = Mathf.Min(Screen.width * 0.54f, 680f);
        float height = 94f + Mathf.Min(PartyCapacity, networkManager.ConnectedClientsList.Count) * 42f;
        float x = (Screen.width - width) * 0.5f;
        float y = Screen.height * 0.16f;
        GUI.color = new Color(0.035f, 0.045f, 0.05f, 0.96f);
        GUI.DrawTexture(new Rect(x, y, width, height), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(x + 18f, y + 12f, width - 36f, 28f), "SCOUTS  /  KILLS  /  LAST STREAK", GUI.skin.label);
        DrawRoster(x + 18f, y + 50f, width - 36f, height - 56f, true);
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

    async void OnClientDisconnected(ulong clientId)
    {
        if (networkManager == null || clientId != networkManager.LocalClientId) return;
        if (disconnectHandling) return;
        joinCode = string.Empty;
        status = "Party connection ended. The host cannot transfer an active mission; solo play is ready.";
        disconnectHandling = true;
        AOTProgression.CancelMission();
        await Task.Yield();
        RestoreScenePlayerCopy();
        AOTGameRuntime.HandlePartyDisconnected();
        disconnectHandling = false;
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
        disconnectHandling = true;
        if (networkManager != null && networkManager.IsListening)
            networkManager.Shutdown();
        joinCode = string.Empty;
        status = "Left the party. Solo play is available.";
        AOTProgression.CancelMission();
        await Task.Yield();
        RestoreScenePlayerCopy();
        AOTGameRuntime.HandlePartyDisconnected();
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
