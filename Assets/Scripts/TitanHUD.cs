
using UnityEngine;

public class TitanHUD : MonoBehaviour
{
    [Header("HUD Settings")]
    public int fontSize = 24;
    public int rightMargin = 25;
    public int topMargin = 20;

    private int totalTitans;
    private int aliveTitans;
    private float fps;
    private float nextTitanRefresh;
    private int lastDisplayedFps = -1;
    private string cachedFpsText = "FPS: 0";
    private GUIStyle hudStyle;

    void Start()
    {
        RefreshTitanCount();
    }

    void Update()
    {
        float currentFPS =
            1f / Mathf.Max(Time.unscaledDeltaTime, 0.0001f);

        fps = Mathf.Lerp(
            fps,
            currentFPS,
            Time.unscaledDeltaTime * 5f
        );
        if (Time.unscaledTime >= nextTitanRefresh)
        {
            RefreshTitanCount();
            nextTitanRefresh = Time.unscaledTime + 0.5f;
        }
    }

    void RefreshTitanCount()
    {
        aliveTitans = TitanHealth.ActiveTitans.Count;
        totalTitans = AOTProgression.MissionActive ? AOTProgression.MissionTitanTarget : aliveTitans;
    }

    void OnGUI()
    {
        if (AOTGameRuntime.IsMenuOpen)
            return;

        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.label);
            hudStyle.fontSize = fontSize;
            hudStyle.fontStyle = FontStyle.Bold;
            hudStyle.normal.textColor = Color.white;
            hudStyle.alignment = TextAnchor.UpperRight;
        }

        hudStyle.fontSize = fontSize;

        int roundedFps = Mathf.RoundToInt(fps);
        if (roundedFps != lastDisplayedFps)
        {
            lastDisplayedFps = roundedFps;
            cachedFpsText = $"FPS: {roundedFps}";
        }

        float width = 250f;
        bool showPing = AOTMultiplayer.IsConnected;
        float height = showPing ? 100f : 70f;
        string labelText = showPing ? cachedFpsText + "\n" + AOTMultiplayer.PingStatus : cachedFpsText;

        GUI.Label(
            new Rect(
                Screen.width - width - rightMargin,
                topMargin,
                width,
                height
            ),
            labelText,
            hudStyle
        );
    }
}
