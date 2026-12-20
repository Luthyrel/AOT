using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using UnityEngine;

/// <summary>Optional dependency-free Discord IPC Rich Presence client for Windows desktop builds.</summary>
public sealed class AOTDiscordPresence : MonoBehaviour
{
    static AOTDiscordPresence instance;
    readonly object stateLock = new object();
    AOTDiscordPresenceConfig config;
    Thread worker;
    volatile bool running;
    string details = "Ana Menüde";
    string state = "Shiganshina için hazırlanıyor";
    string applicationId;
    string largeImageKey;
    string largeImageTooltip;
    int refreshSeconds = 15;
    long missionStartUnix;
    int nonce;

    public static void EnsureStarted(GameObject host)
    {
        if (instance != null || host == null) return;
        instance = host.GetComponent<AOTDiscordPresence>();
        if (instance == null) instance = host.AddComponent<AOTDiscordPresence>();
    }

    public static void SetActivity(string activityDetails, string activityState, long startUnix = 0)
    {
        if (instance == null) return;
        lock (instance.stateLock)
        {
            string nextDetails = activityDetails ?? string.Empty;
            string nextState = activityState ?? string.Empty;
            if (instance.details == nextDetails && instance.state == nextState &&
                instance.missionStartUnix == startUnix)
                return;
            instance.details = nextDetails;
            instance.state = nextState;
            instance.missionStartUnix = startUnix;
        }
    }

    void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(this);
            return;
        }

        instance = this;
        config = Resources.Load<AOTDiscordPresenceConfig>("AOTDiscordPresenceConfig");
        if (config != null)
        {
            applicationId = config.applicationId;
            largeImageKey = config.largeImageKey;
            largeImageTooltip = config.largeImageTooltip;
            refreshSeconds = config.refreshSeconds;
        }
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        if (!string.IsNullOrWhiteSpace(applicationId))
        {
            running = true;
            worker = new Thread(RunIpc) { IsBackground = true, Name = "AOT Discord Presence" };
            worker.Start();
        }
#endif
    }

    void OnApplicationQuit()
    {
        StopPresence();
    }

    void OnDestroy()
    {
        StopPresence();
        if (instance == this) instance = null;
    }

    void StopPresence()
    {
        if (!running && worker == null) return;
        running = false;
        if (worker != null && worker.IsAlive)
            worker.Join(250);
        worker = null;
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    void RunIpc()
    {
        bool loggedPipeMissing = false;
        while (running)
        {
            NamedPipeClientStream pipe = ConnectToDiscord();
            if (pipe == null)
            {
                if (!loggedPipeMissing)
                {
                    loggedPipeMissing = true;
                    UnityEngine.Debug.Log("[DiscordPresence] Discord masaüstü istemcisi (discord-ipc) bulunamadı; bekleniyor.");
                }
                Thread.Sleep(2500);
                continue;
            }
            loggedPipeMissing = false;

            using (pipe)
            {
                try
                {
                    if (pipe.CanTimeout)
                        pipe.ReadTimeout = 5000;

                    WritePacket(pipe, 0, "{\"v\":1,\"client_id\":\"" + Escape(applicationId.Trim()) + "\"}");
                    string handshake = ReadPacket(pipe);
                    if (string.IsNullOrEmpty(handshake))
                    {
                        UnityEngine.Debug.LogWarning("[DiscordPresence] Handshake yanıtı alınamadı.");
                        continue;
                    }
                    if (handshake.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        UnityEngine.Debug.LogWarning("[DiscordPresence] Handshake hata döndürdü: " + SanitizeForLog(handshake));
                        Thread.Sleep(5000);
                        continue;
                    }
                    UnityEngine.Debug.Log("[DiscordPresence] Discord IPC bağlantısı kuruldu (READY).");

                    string lastSnapshot = string.Empty;
                    long lastSend = 0;
                    while (running && pipe.IsConnected)
                    {
                        string snapshot = GetSnapshot();
                        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        int interval = Math.Max(5, refreshSeconds);
                        if (snapshot != lastSnapshot || now - lastSend >= interval)
                        {
                            WritePacket(pipe, 1, BuildActivityPacket(snapshot));
                            string response = ReadPacket(pipe);
                            if (response == null)
                            {
                                UnityEngine.Debug.LogWarning("[DiscordPresence] SET_ACTIVITY yanıtı alınamadı; yeniden bağlanılacak.");
                                break;
                            }
                            if (response.IndexOf("\"evt\":\"ERROR\"", StringComparison.OrdinalIgnoreCase) >= 0)
                                UnityEngine.Debug.LogWarning("[DiscordPresence] SET_ACTIVITY hatası: " + SanitizeForLog(response));
                            lastSnapshot = snapshot;
                            lastSend = now;
                        }
                        Thread.Sleep(200);
                    }

                    if (!running && pipe.IsConnected)
                    {
                        WritePacket(pipe, 1, BuildClearActivityPacket());
                    }
                }
                catch (IOException e)
                {
                    UnityEngine.Debug.LogWarning("[DiscordPresence] IPC IO hatası: " + e.Message);
                }
                catch (ObjectDisposedException) { }
                catch (InvalidOperationException e)
                {
                    UnityEngine.Debug.LogWarning("[DiscordPresence] IPC işlem hatası: " + e.Message);
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("[DiscordPresence] Beklenmeyen IPC hatası: " + e.GetType().Name + ": " + e.Message);
                }
            }
            if (running) Thread.Sleep(1200);
        }
    }

    string SanitizeForLog(string message)
    {
        if (string.IsNullOrEmpty(message)) return string.Empty;
        string trimmedId = applicationId != null ? applicationId.Trim() : string.Empty;
        if (trimmedId.Length > 0)
            message = message.Replace(trimmedId, "<APP_ID>");
        return message.Length > 240 ? message.Substring(0, 240) : message;
    }

    NamedPipeClientStream ConnectToDiscord()
    {
        for (int index = 0; index < 10 && running; index++)
        {
            NamedPipeClientStream pipe = null;
            try
            {
                pipe = new NamedPipeClientStream(".", "discord-ipc-" + index,
                    PipeDirection.InOut, PipeOptions.None);
                pipe.Connect(250);
                return pipe;
            }
            catch (TimeoutException) { pipe?.Dispose(); }
            catch (IOException) { pipe?.Dispose(); }
            catch (UnauthorizedAccessException) { pipe?.Dispose(); }
        }
        return null;
    }

    string GetSnapshot()
    {
        lock (stateLock)
            return details + "\n" + state + "\n" + missionStartUnix;
    }

    string BuildActivityPacket(string snapshot)
    {
        string[] fields = snapshot.Split('\n');
        string imageKey = string.IsNullOrWhiteSpace(largeImageKey) ? "eren_yeager" : largeImageKey.Trim();
        string tooltip = string.IsNullOrWhiteSpace(largeImageTooltip) ? "Eren Yeager" : largeImageTooltip.Trim();
        string assets = "\"assets\":{\"large_image\":\"" + Escape(imageKey) + "\",\"large_text\":\"" + Escape(tooltip) + "\"}";
        string timestamp = long.TryParse(fields.Length > 2 ? fields[2] : "0", out long start) && start > 0
            ? ",\"timestamps\":{\"start\":" + start + "}"
            : string.Empty;
        string activity = "{\"details\":\"" + Escape(fields.Length > 0 ? fields[0] : string.Empty) +
            "\",\"state\":\"" + Escape(fields.Length > 1 ? fields[1] : string.Empty) + "\"," + assets + timestamp + "}";
        int processId = Process.GetCurrentProcess().Id;
        return "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + processId +
            ",\"activity\":" + activity + "},\"nonce\":\"aot-" + (++nonce) + "\"}";
    }

    string BuildClearActivityPacket()
    {
        int processId = Process.GetCurrentProcess().Id;
        return "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + processId +
            ",\"activity\":null},\"nonce\":\"aot-" + (++nonce) + "\"}";
    }

    static string Escape(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        return value.Replace("\\", "\\\\").Replace("\"", "\\\"")
            .Replace("\r", "\\r").Replace("\n", "\\n");
    }

    static void WritePacket(Stream stream, int opcode, string json)
    {
        byte[] payload = Encoding.UTF8.GetBytes(json);
        byte[] header = new byte[8];
        Buffer.BlockCopy(BitConverter.GetBytes(opcode), 0, header, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(payload.Length), 0, header, 4, 4);
        stream.Write(header, 0, header.Length);
        stream.Write(payload, 0, payload.Length);
        stream.Flush();
    }

    static string ReadPacket(Stream stream)
    {
        byte[] header = new byte[8];
        if (!ReadExact(stream, header, header.Length)) return null;
        int length = BitConverter.ToInt32(header, 4);
        if (length < 0 || length > 1024 * 1024) return null;
        byte[] payload = new byte[length];
        return ReadExact(stream, payload, length) ? Encoding.UTF8.GetString(payload) : null;
    }

    static bool ReadExact(Stream stream, byte[] buffer, int length)
    {
        int offset = 0;
        while (offset < length)
        {
            int read = stream.Read(buffer, offset, length - offset);
            if (read <= 0) return false;
            offset += read;
        }
        return true;
    }
#endif
}
