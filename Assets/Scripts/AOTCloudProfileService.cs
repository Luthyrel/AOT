using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Optional, no-billing Firebase Spark integration for globally reserved names
/// and persistent online leaderboards. Offline missions do not depend on it.
/// Uses Firebase's documented REST APIs so the project does not need an SDK.
/// </summary>
public sealed class AOTCloudProfileService : MonoBehaviour
{
    const string RefreshTokenKey = "AOT_FirebaseRefreshToken";
    const string UserIdKey = "AOT_FirebaseUserId";
    const string PendingReportsKey = "AOT_FirebasePendingMissionReports";
    const int MaxQueuedReports = 100;
    const int RequestTimeoutSeconds = 10;
    const string AuthSignUpUrl = "https://identitytoolkit.googleapis.com/v1/accounts:signUp?key=";
    const string AuthRefreshUrl = "https://securetoken.googleapis.com/v1/token?key=";
    const string FirestoreUrl = "https://firestore.googleapis.com/v1/projects/";

    [Serializable] sealed class AuthResponse
    {
        public string idToken;
        public string refreshToken;
        public string expiresIn;
        public string localId;
        public string id_token;
        public string refresh_token;
        public string expires_in;
        public string user_id;
    }

    [Serializable] sealed class FirebaseErrorEnvelope
    {
        public FirebaseRestError error;
    }

    [Serializable] sealed class FirebaseRestError
    {
        public int code;
        public string message;
        public FirebaseRestErrorItem[] errors;
    }

    [Serializable] sealed class FirebaseRestErrorItem
    {
        public string message;
    }

    [Serializable] sealed class FirestoreValue
    {
        public string stringValue;
        public string integerValue;
        public string doubleValue;
    }

    [Serializable] sealed class FirestoreFields
    {
        public FirestoreValue nickname;
        public FirestoreValue totalTitanKills;
        public FirestoreValue totalOdmDamage;
        public FirestoreValue missionCompletes;
        public FirestoreValue bestKillStreak;
    }

    [Serializable] sealed class FirestoreDocument
    {
        public string name;
        public FirestoreFields fields;
    }

    [Serializable] sealed class FirestoreQueryRow
    {
        public FirestoreDocument document;
    }

    [Serializable] sealed class FirestoreQueryRoot
    {
        public FirestoreQueryRow[] rows;
    }

    [Serializable] sealed class PendingReport
    {
        public string id;
        public int kills;
        public int damage;
        public int completes;
        public int bestStreak;
    }

    [Serializable] sealed class PendingReportCollection
    {
        public PendingReport[] reports;
    }

    [Serializable] public sealed class LeaderboardEntry
    {
        public string nickname;
        public long score;
    }

    sealed class HttpResult
    {
        public long code;
        public string body;
        public string error;
        public bool Success => code >= 200 && code < 300 && string.IsNullOrEmpty(error);
    }

    static AOTCloudProfileService instance;
    AOTFirebaseProjectConfig config;
    string idToken;
    string refreshToken;
    string userId;
    string lastAuthenticationFailure;
    long tokenExpiryUtc;
    string nickname = string.Empty;
    string status = "Online profile is not configured.";
    bool ready;
    bool busy;
    readonly List<LeaderboardEntry>[] leaderboards =
    {
        new List<LeaderboardEntry>(), new List<LeaderboardEntry>(),
        new List<LeaderboardEntry>(), new List<LeaderboardEntry>()
    };

    public static AOTCloudProfileService Instance => instance;
    public bool IsConfigured => config != null && config.IsConfigured;
    public bool IsReady => ready;
    public bool IsBusy => busy;
    public string Status => status;
    public string Nickname => nickname;
    public bool NeedsNickname => ready && string.IsNullOrEmpty(nickname);

    public static AOTCloudProfileService EnsureStarted()
    {
        if (instance != null) return instance;
        instance = FindAnyObjectByType<AOTCloudProfileService>();
        if (instance == null)
            instance = new GameObject("AOT Online Profile (Optional)").AddComponent<AOTCloudProfileService>();
        return instance;
    }

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
        DontDestroyOnLoad(gameObject);
        config = Resources.Load<AOTFirebaseProjectConfig>("AOTFirebaseProjectConfig");
        if (config == null || !config.IsConfigured)
        {
            SetStatus("Online profile is not configured. Single-player remains available.");
            return;
        }
        InitializeAsync();
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    async void InitializeAsync()
    {
        if (busy) return;
        busy = true;
        string initializationStage = "reading saved guest identity";
        try
        {
            refreshToken = PlayerPrefs.GetString(RefreshTokenKey, string.Empty);
            userId = PlayerPrefs.GetString(UserIdKey, string.Empty);
            if (!string.IsNullOrEmpty(refreshToken))
            {
                initializationStage = "refreshing saved Firebase guest identity";
                if (!await RefreshIdentityAsync())
                    throw new InvalidOperationException(lastAuthenticationFailure ??
                        "Could not restore the saved guest identity; it was kept for retry.");
            }
            if (string.IsNullOrEmpty(refreshToken))
            {
                initializationStage = "creating anonymous Firebase guest identity";
                if (!await CreateAnonymousIdentityAsync())
                    throw new InvalidOperationException(lastAuthenticationFailure ??
                        "Could not create an online guest identity.");
            }

            ready = true;
            initializationStage = "loading the cloud profile";
            await LoadProfileAsync();
            SetStatus(string.IsNullOrEmpty(nickname)
                ? "Online identity ready. Choose an unused nickname."
                : "Online as " + nickname + ".");
            await UploadPendingReportsAsync();
        }
        catch (Exception exception)
        {
            ready = false;
            Debug.LogError("[AOT Firebase] Initialization failed during " + initializationStage + ": " +
                exception.GetType().Name + ": " + exception.Message, this);
            SetStatus("Online services unavailable; single-player is unaffected. " + exception.Message);
        }
        finally
        {
            busy = false;
            if (ready && ReadPendingReports().reports.Length > 0)
                await UploadPendingReportsAsync();
        }
    }

    public async Task<bool> SaveNicknameAsync(string requestedName)
    {
        if (!ready || busy) { SetStatus("Online profile is not ready."); return false; }
        string candidate = (requestedName ?? string.Empty).Trim();
        if (!IsValidNickname(candidate))
        {
            SetStatus("Use 3–16 letters, numbers, or underscores.");
            return false;
        }
        if (string.Equals(candidate, nickname, StringComparison.OrdinalIgnoreCase)) return true;

        busy = true;
        SetStatus("Reserving nickname…");
        try
        {
            await EnsureFreshTokenAsync();
            string key = candidate.ToLowerInvariant();
            string nicknameDocument = DocumentName("nicknames/" + key);
            string playerDocument = DocumentName("players/" + userId);
            string body = "{\"writes\":[" +
                "{\"update\":{\"name\":\"" + nicknameDocument + "\",\"fields\":{" +
                    "\"uid\":{\"stringValue\":\"" + EscapeJson(userId) + "\"}," +
                    "\"nickname\":{\"stringValue\":\"" + EscapeJson(candidate) + "\"}}}," +
                    "\"currentDocument\":{\"exists\":false}}," +
                "{\"update\":{\"name\":\"" + playerDocument + "\",\"fields\":{" +
                    "\"nickname\":{\"stringValue\":\"" + EscapeJson(candidate) + "\"}}}," +
                    "\"updateMask\":{\"fieldPaths\":[\"nickname\"]}}]}";

            HttpResult result = await SendJsonAsync(CommitUrl(), body);
            if (!result.Success)
            {
                // Firestore reports a failed create precondition differently across API
                // versions. The create-only commit itself still guarantees one winner.
                HttpResult existingClaim = await SendAsync(DocumentUrl("nicknames/" + candidate.ToLowerInvariant()), "GET", null, true);
                SetStatus(existingClaim.Success
                    ? "That nickname has already been claimed. Try another one."
                    : "Nickname could not be saved (" + result.code + "). Check Firestore setup.");
                return false;
            }

            nickname = candidate;
            PlayerPrefs.SetString("AOT_OnlineNickname", nickname);
            PlayerPrefs.Save();
            SetStatus("Nickname saved online: " + nickname + ".");
            return true;
        }
        catch (Exception exception)
        {
            SetStatus("Nickname service unavailable. " + exception.Message);
            return false;
        }
        finally
        {
            busy = false;
            if (ready && !string.IsNullOrEmpty(nickname) && ReadPendingReports().reports.Length > 0)
                await UploadPendingReportsAsync();
        }
    }

    public IReadOnlyList<LeaderboardEntry> GetLeaderboard(int index) =>
        leaderboards[Mathf.Clamp(index, 0, leaderboards.Length - 1)];

    public async Task RefreshLeaderboardsAsync()
    {
        if (!ready || busy) { SetStatus("Online profile is not ready."); return; }
        busy = true;
        SetStatus("Loading online leaderboards…");
        try
        {
            await EnsureFreshTokenAsync();
            Task<List<LeaderboardEntry>>[] requests = new Task<List<LeaderboardEntry>>[4];
            string[] orderFields = { "totalTitanKills", "totalOdmDamage", "missionCompletes", "bestKillStreak" };
            for (int i = 0; i < requests.Length; i++) requests[i] = LoadLeaderboardAsync(orderFields[i]);
            List<LeaderboardEntry>[] loaded = await Task.WhenAll(requests);
            for (int i = 0; i < loaded.Length; i++)
            {
                leaderboards[i].Clear();
                leaderboards[i].AddRange(loaded[i]);
            }
            SetStatus("Online leaderboards updated.");
        }
        catch (Exception exception) { SetStatus("Could not load leaderboards. " + exception.Message); }
        finally { busy = false; }
    }

    /// <summary>Queues a real run report, then submits it when online. It is never shown as a leaderboard score until cloud accepted.</summary>
    public static void ReportMission(string runId, int kills, int damage, bool completed, int bestStreak)
    {
        AOTCloudProfileService service = null;
        try
        {
            service = EnsureStarted();
            if (service == null || !service.IsConfigured || string.IsNullOrEmpty(runId)) return;
            PendingReportCollection collection = service.ReadPendingReports();
            foreach (PendingReport existing in collection.reports)
                if (existing.id == runId) return;

            if (collection.reports.Length >= MaxQueuedReports)
            {
                service.SetStatus("Online score queue is full; the mission remains saved locally.");
                return;
            }

            List<PendingReport> reports = new List<PendingReport>(collection.reports)
            {
                new PendingReport
                {
                    id = runId,
                    kills = Mathf.Max(0, kills),
                    damage = Mathf.Max(0, damage),
                    completes = completed ? 1 : 0,
                    bestStreak = Mathf.Max(0, bestStreak)
                }
            };
            collection.reports = reports.ToArray();
            PlayerPrefs.SetString(PendingReportsKey, JsonUtility.ToJson(collection));
            PlayerPrefs.Save();
            // The upload routine handles network errors internally; this is intentionally
            // queued from a synchronous mission-completion callback.
            if (service.ready && !service.busy) _ = service.UploadPendingReportsAsync();
        }
        catch (Exception exception)
        {
            if (service != null) service.SetStatus("Online score sync failed; the mission remains complete. " + exception.Message);
        }
    }

    async Task UploadPendingReportsAsync()
    {
        if (!ready || busy || string.IsNullOrEmpty(nickname)) return;
        PendingReportCollection collection = ReadPendingReports();
        if (collection.reports.Length == 0) return;
        busy = true;
        try
        {
            await EnsureFreshTokenAsync();
            HashSet<string> acceptedIds = new HashSet<string>();
            for (int i = 0; i < collection.reports.Length; i++)
            {
                PendingReport report = collection.reports[i];
                bool accepted = false;
                try { accepted = await UploadReportAsync(report); }
                catch { accepted = false; }
                if (accepted) acceptedIds.Add(report.id);
            }
            // Preserve reports queued while this asynchronous upload was in flight.
            PendingReportCollection latest = ReadPendingReports();
            List<PendingReport> remaining = new List<PendingReport>(latest.reports.Length);
            foreach (PendingReport report in latest.reports)
                if (!acceptedIds.Contains(report.id)) remaining.Add(report);
            latest.reports = remaining.ToArray();
            PlayerPrefs.SetString(PendingReportsKey, JsonUtility.ToJson(latest));
            PlayerPrefs.Save();
            if (remaining.Count > 0) SetStatus("Some scores are queued until the online service is available.");
        }
        catch (Exception exception)
        {
            SetStatus("Online score sync paused; the local mission remains complete. " + exception.Message);
        }
        finally { busy = false; }
    }

    async Task<bool> UploadReportAsync(PendingReport report)
    {
        string reportId = userId + "_" + report.id;
        string reportDocument = DocumentName("missionReports/" + reportId);
        string playerDocument = DocumentName("players/" + userId);
        string reportFields = "\"uid\":{\"stringValue\":\"" + EscapeJson(userId) + "\"}," +
                              "\"reportKey\":{\"stringValue\":\"" + EscapeJson(reportId) + "\"}," +
                              "\"runId\":{\"stringValue\":\"" + EscapeJson(report.id) + "\"}," +
                              "\"kills\":{\"integerValue\":\"" + report.kills + "\"}," +
                              "\"damage\":{\"integerValue\":\"" + report.damage + "\"}," +
                              "\"completes\":{\"integerValue\":\"" + report.completes + "\"}," +
                              "\"bestStreak\":{\"integerValue\":\"" + report.bestStreak + "\"}";
        string transforms = "[{\"fieldPath\":\"totalTitanKills\",\"increment\":{\"integerValue\":\"" + report.kills + "\"}}," +
                            "{\"fieldPath\":\"totalOdmDamage\",\"increment\":{\"integerValue\":\"" + report.damage + "\"}}," +
                            "{\"fieldPath\":\"missionCompletes\",\"increment\":{\"integerValue\":\"" + report.completes + "\"}}," +
                            "{\"fieldPath\":\"bestKillStreak\",\"maximum\":{\"integerValue\":\"" + report.bestStreak + "\"}}]";
        string body = "{\"writes\":[" +
            "{\"update\":{\"name\":\"" + reportDocument + "\",\"fields\":{" + reportFields + "}}," +
             "\"currentDocument\":{\"exists\":false}}," +
            "{\"update\":{\"name\":\"" + playerDocument + "\",\"fields\":{" +
                "\"lastReportKey\":{\"stringValue\":\"" + EscapeJson(reportId) + "\"}}}," +
             "\"updateMask\":{\"fieldPaths\":[\"lastReportKey\"]}," +
             "\"updateTransforms\":" + transforms + "}]}";
        HttpResult result = await SendJsonAsync(CommitUrl(), body);
        if (result.Success) return true;
        // A lost HTTP response may hide a successful commit. The create-only report ID
        // lets us confirm success without incrementing the leaderboard a second time.
        // Firestore can report a failed create precondition as either 400 or 409.
        HttpResult existing = await SendAsync(DocumentUrl("missionReports/" + reportId), "GET", null, true);
        return existing.Success;
    }

    async Task<bool> CreateAnonymousIdentityAsync()
    {
        lastAuthenticationFailure = null;
        HttpResult result = await SendJsonAsync(AuthSignUpUrl + UnityWebRequest.EscapeURL(config.webApiKey),
            "{\"returnSecureToken\":true}", false);
        if (!result.Success)
        {
            lastAuthenticationFailure = "Anonymous Firebase sign-in request failed: " + DescribeFirebaseFailure(result);
            SetStatus("Anonymous online sign-in failed (" + result.code + ").");
            return false;
        }

        AuthResponse response = JsonUtility.FromJson<AuthResponse>(result.body);
        if (response == null || string.IsNullOrEmpty(response.idToken) ||
            string.IsNullOrEmpty(response.refreshToken) || string.IsNullOrEmpty(response.localId))
        {
            lastAuthenticationFailure = "Firebase anonymous sign-in returned HTTP " + result.code +
                " but its success response did not contain the expected identity tokens and user ID.";
            return false;
        }

        ApplyAuthResponse(response, false);
        return true;
    }

    async Task<bool> RefreshIdentityAsync()
    {
        lastAuthenticationFailure = null;
        string body = "grant_type=refresh_token&refresh_token=" + UnityWebRequest.EscapeURL(refreshToken);
        HttpResult result = await SendFormAsync(AuthRefreshUrl + UnityWebRequest.EscapeURL(config.webApiKey), body);
        if (!result.Success)
        {
            lastAuthenticationFailure = "Firebase guest-token refresh failed: " + DescribeFirebaseFailure(result);
            return false;
        }
        AuthResponse response = JsonUtility.FromJson<AuthResponse>(result.body);
        ApplyAuthResponse(response, true);
        return !string.IsNullOrEmpty(idToken) && !string.IsNullOrEmpty(refreshToken);
    }

    void ApplyAuthResponse(AuthResponse response, bool snakeCase)
    {
        if (response == null) throw new InvalidOperationException("Firebase returned an invalid identity response.");
        idToken = snakeCase ? response.id_token : response.idToken;
        refreshToken = snakeCase ? response.refresh_token : response.refreshToken;
        userId = snakeCase ? response.user_id : response.localId;
        string expiry = snakeCase ? response.expires_in : response.expiresIn;
        if (!long.TryParse(expiry, NumberStyles.Integer, CultureInfo.InvariantCulture, out long seconds)) seconds = 3600;
        tokenExpiryUtc = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + seconds;
        PlayerPrefs.SetString(RefreshTokenKey, refreshToken ?? string.Empty);
        PlayerPrefs.SetString(UserIdKey, userId ?? string.Empty);
        PlayerPrefs.Save();
    }

    async Task EnsureFreshTokenAsync()
    {
        if (tokenExpiryUtc - DateTimeOffset.UtcNow.ToUnixTimeSeconds() > 90) return;
        if (!await RefreshIdentityAsync()) throw new InvalidOperationException("Online guest token expired.");
    }

    async Task LoadProfileAsync()
    {
        HttpResult result = await SendAsync(DocumentUrl("players/" + userId), "GET", null, true);
        if (result.code == 404) { nickname = string.Empty; return; }
        if (!result.Success) throw new InvalidOperationException("Could not read online profile (" + result.code + ").");
        FirestoreDocument document = JsonUtility.FromJson<FirestoreDocument>(result.body);
        nickname = document != null && document.fields != null && document.fields.nickname != null
            ? document.fields.nickname.stringValue ?? string.Empty : string.Empty;
        PlayerPrefs.SetString("AOT_OnlineNickname", nickname);
        PlayerPrefs.Save();
    }

    async Task<List<LeaderboardEntry>> LoadLeaderboardAsync(string field)
    {
        string body = "{\"structuredQuery\":{" +
            "\"from\":[{\"collectionId\":\"players\"}]," +
            "\"orderBy\":[{\"field\":{\"fieldPath\":\"" + field + "\"},\"direction\":\"DESCENDING\"}]," +
            "\"limit\":10}}";
        HttpResult result = await SendJsonAsync(FirestoreUrlForCollection("documents:runQuery"), body);
        if (!result.Success) throw new InvalidOperationException("Leaderboard query failed (" + result.code + ").");
        List<LeaderboardEntry> entries = new List<LeaderboardEntry>();
        string json = result.body.Trim();
        if (string.IsNullOrEmpty(json) || json == "[]") return entries;
        FirestoreQueryRoot root = JsonUtility.FromJson<FirestoreQueryRoot>("{\"rows\":" + json + "}");
        if (root == null || root.rows == null) return entries;
        foreach (FirestoreQueryRow row in root.rows)
        {
            if (row == null || row.document == null || row.document.fields == null) continue;
            FirestoreFields fields = row.document.fields;
            if (fields.nickname == null || string.IsNullOrEmpty(fields.nickname.stringValue)) continue;
            FirestoreValue scoreField = GetScoreField(fields, field);
            if (scoreField == null) continue;
            long score = ParseScore(scoreField);
            if (score <= 0) continue;
            entries.Add(new LeaderboardEntry { nickname = fields.nickname.stringValue, score = score });
        }
        return entries;
    }

    static FirestoreValue GetScoreField(FirestoreFields fields, string name)
    {
        switch (name)
        {
            case "totalTitanKills": return fields.totalTitanKills;
            case "totalOdmDamage": return fields.totalOdmDamage;
            case "missionCompletes": return fields.missionCompletes;
            default: return fields.bestKillStreak;
        }
    }

    static long ParseScore(FirestoreValue value)
    {
        if (value == null) return 0;
        if (long.TryParse(value.integerValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out long integer)) return integer;
        if (double.TryParse(value.doubleValue, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) return (long)number;
        return 0;
    }

    async Task<HttpResult> SendJsonAsync(string url, string body, bool authorize = true) =>
        await SendAsync(url, "POST", body, authorize);

    async Task<HttpResult> SendFormAsync(string url, string body)
    {
        using (UnityWebRequest request = new UnityWebRequest(url, "POST"))
        {
            request.timeout = RequestTimeoutSeconds;
            request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/x-www-form-urlencoded");
            return await CompleteRequestAsync(request);
        }
    }

    async Task<HttpResult> SendAsync(string url, string method, string body, bool authorize)
    {
        using (UnityWebRequest request = new UnityWebRequest(url, method))
        {
            request.timeout = RequestTimeoutSeconds;
            if (body != null) request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
            request.downloadHandler = new DownloadHandlerBuffer();
            if (body != null) request.SetRequestHeader("Content-Type", "application/json");
            if (authorize && !string.IsNullOrEmpty(idToken)) request.SetRequestHeader("Authorization", "Bearer " + idToken);
            return await CompleteRequestAsync(request);
        }
    }

    static async Task<HttpResult> CompleteRequestAsync(UnityWebRequest request)
    {
        UnityWebRequestAsyncOperation operation = request.SendWebRequest();
        while (!operation.isDone) await Task.Yield();
        return new HttpResult
        {
            code = request.responseCode,
            body = request.downloadHandler != null ? request.downloadHandler.text : string.Empty,
            error = request.result == UnityWebRequest.Result.ConnectionError || request.result == UnityWebRequest.Result.DataProcessingError
                ? request.error : string.Empty
        };
    }

    static string DescribeFirebaseFailure(HttpResult result)
    {
        FirebaseRestError firebaseError = null;
        if (!string.IsNullOrEmpty(result.body))
        {
            try
            {
                FirebaseErrorEnvelope envelope = JsonUtility.FromJson<FirebaseErrorEnvelope>(result.body);
                if (envelope != null) firebaseError = envelope.error;
            }
            catch (Exception) { /* Keep the transport/status details if Firebase returned non-JSON. */ }
        }

        StringBuilder description = new StringBuilder();
        description.Append(result.code > 0 ? "HTTP " + result.code : "No HTTP response");
        if (firebaseError != null)
        {
            if (firebaseError.code > 0) description.Append("; Firebase error code ").Append(firebaseError.code);
            string message = firebaseError.message;
            if (string.IsNullOrEmpty(message) && firebaseError.errors != null)
                foreach (FirebaseRestErrorItem item in firebaseError.errors)
                    if (item != null && !string.IsNullOrEmpty(item.message)) { message = item.message; break; }
            if (!string.IsNullOrEmpty(message)) description.Append(": ").Append(message);
        }
        if (!string.IsNullOrEmpty(result.error)) description.Append("; transport error: ").Append(result.error);
        else if (firebaseError == null ||
            (string.IsNullOrEmpty(firebaseError.message) && (firebaseError.errors == null || firebaseError.errors.Length == 0)))
            description.Append("; Firebase returned no readable error message");
        return description.ToString();
    }

    string CommitUrl() => FirestoreUrlForCollection("documents:commit");
    string FirestoreUrlForCollection(string suffix) => FirestoreUrl +
        UnityWebRequest.EscapeURL(config.projectId) + "/databases/(default)/" + suffix;
    string DocumentUrl(string relativePath) => "https://firestore.googleapis.com/v1/" + DocumentName(relativePath);
    string DocumentName(string relativePath) => "projects/" + config.projectId + "/databases/(default)/documents/" + relativePath;

    PendingReportCollection ReadPendingReports()
    {
        string json = PlayerPrefs.GetString(PendingReportsKey, string.Empty);
        if (string.IsNullOrEmpty(json)) return new PendingReportCollection { reports = Array.Empty<PendingReport>() };
        try
        {
            PendingReportCollection result = JsonUtility.FromJson<PendingReportCollection>(json);
            if (result == null || result.reports == null) result = new PendingReportCollection { reports = Array.Empty<PendingReport>() };
            return result;
        }
        catch { return new PendingReportCollection { reports = Array.Empty<PendingReport>() }; }
    }

    static bool IsValidNickname(string value)
    {
        if (value.Length < 3 || value.Length > 16) return false;
        for (int i = 0; i < value.Length; i++)
        {
            char character = value[i];
            if (!(character >= 'a' && character <= 'z') && !(character >= 'A' && character <= 'Z') &&
                !(character >= '0' && character <= '9') && character != '_') return false;
        }
        return true;
    }

    static string EscapeJson(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        StringBuilder builder = new StringBuilder(value.Length + 8);
        foreach (char c in value)
        {
            switch (c)
            {
                case '"': builder.Append("\\\""); break;
                case '\\': builder.Append("\\\\"); break;
                case '\b': builder.Append("\\b"); break;
                case '\f': builder.Append("\\f"); break;
                case '\n': builder.Append("\\n"); break;
                case '\r': builder.Append("\\r"); break;
                case '\t': builder.Append("\\t"); break;
                default: if (c < 32) builder.Append("\\u" + ((int)c).ToString("x4")); else builder.Append(c); break;
            }
        }
        return builder.ToString();
    }

    void SetStatus(string message) => status = message;
}
