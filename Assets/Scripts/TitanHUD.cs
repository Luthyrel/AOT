
using UnityEngine;

public class TitanHUD : MonoBehaviour
{
    [Header("HUD Settings")]
    public int fontSize = 24;
    public int rightMargin = 25;
    public int topMargin = 20;

    private int totalTitans;
    private float fps;
    private GUIStyle hudStyle;

    void Start()
    {
        totalTitans = FindObjectsByType<TitanHealth>().Length;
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
    }

    void OnGUI()
    {
        if (hudStyle == null)
        {
            hudStyle = new GUIStyle(GUI.skin.label);
            hudStyle.fontSize = fontSize;
            hudStyle.fontStyle = FontStyle.Bold;
            hudStyle.normal.textColor = Color.white;
            hudStyle.alignment = TextAnchor.UpperRight;
        }

        hudStyle.fontSize = fontSize;

        int aliveTitans =
            FindObjectsByType<TitanHealth>().Length;

        int killedTitans = Mathf.Clamp(
            totalTitans - aliveTitans,
            0,
            totalTitans
        );

        float width = 250f;
        float height = 70f;

        GUI.Label(
            new Rect(
                Screen.width - width - rightMargin,
                topMargin,
                width,
                height
            ),
            $"FPS: {Mathf.RoundToInt(fps)}\nTitan: {killedTitans}/{totalTitans}",
            hudStyle
        );
    }
}
