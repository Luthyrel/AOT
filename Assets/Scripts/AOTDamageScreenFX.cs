using UnityEngine;

/// <summary>
/// Renders a procedural red screen-edge vignette on the local player when taking heavy damage
/// and a pulsing low-health crimson vignette as HP drops below 45%.
/// </summary>
[DisallowMultipleComponent]
public sealed class AOTDamageScreenFX : MonoBehaviour
{
    private static Texture2D vignetteTexture;
    private TitanPlayerController playerController;
    private float hitFlashIntensity;
    private float hitFlashFadeSpeed = 1.6f;
    private bool isLocalPlayer = true;

    public void Initialize(TitanPlayerController owner, bool localControlled)
    {
        playerController = owner;
        isLocalPlayer = localControlled;
    }

    public void TriggerHitFlash(float damageAmount, float maxHealth)
    {
        if (!isLocalPlayer || damageAmount <= 0f)
            return;

        float ratio = maxHealth > 0f ? Mathf.Clamp01(damageAmount / maxHealth) : 0.3f;
        // Strong, clearly readable crimson flash that lingers smoothly after a hit.
        float added = Mathf.Lerp(0.58f, 0.96f, Mathf.Clamp01(ratio * 2.0f));
        hitFlashIntensity = Mathf.Clamp01(Mathf.Max(hitFlashIntensity, added));
        hitFlashFadeSpeed = Mathf.Lerp(0.65f, 0.38f, Mathf.Clamp01(ratio * 1.8f));
    }

    void Awake()
    {
        if (playerController == null)
            playerController = GetComponent<TitanPlayerController>();
    }

    void Update()
    {
        if (hitFlashIntensity > 0f)
            hitFlashIntensity = Mathf.MoveTowards(hitFlashIntensity, 0f, Time.unscaledDeltaTime * hitFlashFadeSpeed);
    }

    void OnGUI()
    {
        if (!isLocalPlayer || playerController == null || playerController.isDead)
            return;

        float hpRatio = playerController.maxHealth > 0
            ? Mathf.Clamp01(playerController.currentHealth / (float)playerController.maxHealth)
            : 1f;

        float lowHpAlpha = 0f;
        if (hpRatio < 0.25f)
        {
            // Keep strong red edge effects continuously active until HP recovers above 25%.
            float severity = 1f - Mathf.InverseLerp(0.02f, 0.25f, hpRatio);
            float pulseSpeed = Mathf.Lerp(2.8f, 5.2f, severity);
            float pulse = 0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * pulseSpeed);
            lowHpAlpha = Mathf.Lerp(0.68f, 0.94f, severity) * pulse;
        }

        float totalAlpha = Mathf.Clamp01(Mathf.Max(lowHpAlpha, hitFlashIntensity) + Mathf.Min(lowHpAlpha, hitFlashIntensity) * 0.20f);
        if (totalAlpha <= 0.01f)
            return;

        EnsureVignetteTexture();

        Color prevColor = GUI.color;
        int prevDepth = GUI.depth;
        GUI.depth = 50; // Draw behind HUD text and QTE prompts while keeping screen edges crimson.
        GUI.color = new Color(0.82f, 0.04f, 0.05f, totalAlpha);
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), vignetteTexture, ScaleMode.StretchToFill);
        GUI.color = prevColor;
        GUI.depth = prevDepth;
    }

    static void EnsureVignetteTexture()
    {
        if (vignetteTexture != null)
            return;

        const int size = 256;
        vignetteTexture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color[] pixels = new Color[size * size];
        float invHalf = 2f / (size - 1);

        for (int y = 0; y < size; y++)
        {
            float ny = y * invHalf - 1f;
            for (int x = 0; x < size; x++)
            {
                float nx = x * invHalf - 1f;
                // Elliptical edge falloff: crystal-clear center, strong crimson borders.
                float dist = Mathf.Sqrt(nx * nx * 0.92f + ny * ny * 1.08f);
                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.50f, 1.18f, dist));
                alpha *= alpha * 0.95f;
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        vignetteTexture.SetPixels(pixels);
        vignetteTexture.Apply(false, true);
    }
}
