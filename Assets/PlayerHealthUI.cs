
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-9000)]
public class PlayerHealthUI : MonoBehaviour
{
    private TitanPlayerController player;
    private RectTransform fillRect;
    private Text healthText;
    private GameObject deathPanel;
    private bool deathScreenShown;

    private const float BarWidth = 320f;
    private const float BarHeight = 22f;

    void Start()
    {
        if (AOTGameRuntime.IsRunning)
        {
            enabled = false;
            return;
        }
        player = GetComponent<TitanPlayerController>();

        GameObject canvasObject = new GameObject("Health Canvas");
        Canvas canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);

        canvasObject.AddComponent<GraphicRaycaster>();

        GameObject border = CreateUI("Health Border", canvasObject.transform);
        Image borderImage = border.AddComponent<Image>();
        borderImage.color = new Color(0.04f, 0.05f, 0.07f, 0.95f);
        SetBottomRect(border.GetComponent<RectTransform>(),
            BarWidth + 8f, BarHeight + 8f, 32f);

        GameObject background = CreateUI("Health Background", border.transform);
        Image bgImage = background.AddComponent<Image>();
        bgImage.color = new Color(0.22f, 0.06f, 0.07f);
        SetCenteredRect(background.GetComponent<RectTransform>(),
            BarWidth, BarHeight);

        GameObject fill = CreateUI("Health Fill", background.transform);
        Image fillImage = fill.AddComponent<Image>();
        fillImage.color = new Color(0.85f, 0.12f, 0.16f);

        fillRect = fill.GetComponent<RectTransform>();
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.pivot = new Vector2(0f, 0.5f);
        fillRect.anchoredPosition = Vector2.zero;
        fillRect.sizeDelta = new Vector2(BarWidth, 0f);

        GameObject textObject = CreateUI("Health Text", canvasObject.transform);
        healthText = textObject.AddComponent<Text>();
        healthText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        healthText.fontSize = 20;
        healthText.fontStyle = FontStyle.Bold;
        healthText.alignment = TextAnchor.MiddleCenter;
        healthText.color = Color.white;

        SetBottomRect(textObject.GetComponent<RectTransform>(),
            200f, 32f, 67f);

        CreateDeathScreen(canvasObject.transform);
        UpdateHealthBar();
    }

    void Update()
    {
        UpdateHealthBar();

        if (player != null && player.isDead && !deathScreenShown)
        {
            deathScreenShown = true;
            if (!AOTGameRuntime.IsRunning)
                deathPanel.SetActive(true);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
    }

    GameObject CreateUI(string objectName, Transform parent)
    {
        GameObject obj = new GameObject(objectName);
        obj.transform.SetParent(parent, false);
        return obj;
    }

    void SetBottomRect(RectTransform rect, float width, float height, float y)
    {
        rect.anchorMin = new Vector2(0.5f, 0f);
        rect.anchorMax = new Vector2(0.5f, 0f);
        rect.pivot = new Vector2(0.5f, 0f);
        rect.anchoredPosition = new Vector2(0f, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    void SetCenteredRect(RectTransform rect, float width, float height)
    {
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(width, height);
    }

    void UpdateHealthBar()
    {
        if (player == null || fillRect == null)
            return;

        float percent = player.maxHealth > 0
            ? Mathf.Clamp01((float)player.currentHealth / player.maxHealth)
            : 0f;

        fillRect.sizeDelta = new Vector2(BarWidth * percent, 0f);
        healthText.text = player.currentHealth + " / " + player.maxHealth;
    }

    void CreateDeathScreen(Transform canvasTransform)
    {
        if (FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() == null)
        {
            GameObject eventSystem = new GameObject("EventSystem");
            eventSystem.AddComponent<UnityEngine.EventSystems.EventSystem>();
            eventSystem.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
        }
        deathPanel = CreateUI("Death Panel", canvasTransform);
        RectTransform panelRect = deathPanel.AddComponent<RectTransform>();
        panelRect.anchorMin = Vector2.zero;
        panelRect.anchorMax = Vector2.one;
        panelRect.offsetMin = Vector2.zero;
        panelRect.offsetMax = Vector2.zero;

        Image overlay = deathPanel.AddComponent<Image>();
        overlay.color = new Color(0.015f, 0.015f, 0.025f, 0.94f);

        GameObject titleObject = CreateUI("Death Title", deathPanel.transform);
        Text title = titleObject.AddComponent<Text>();
        title.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        title.text = "ÖLDÜN!";
        title.fontSize = 64;
        title.fontStyle = FontStyle.Bold;
        title.alignment = TextAnchor.MiddleCenter;
        title.color = new Color(0.9f, 0.08f, 0.12f);

        RectTransform titleRect = title.GetComponent<RectTransform>();
        titleRect.anchorMin = new Vector2(0.5f, 0.5f);
        titleRect.anchorMax = new Vector2(0.5f, 0.5f);
        titleRect.pivot = new Vector2(0.5f, 0.5f);
        titleRect.anchoredPosition = new Vector2(0f, 115f);
        titleRect.sizeDelta = new Vector2(600f, 100f);

        CreateButton(deathPanel.transform, "YENİDEN BAŞLAT",
            new Vector2(0f, 0f), RestartGame);

        CreateButton(deathPanel.transform, "OYUNDAN ÇIK",
            new Vector2(0f, -75f), QuitGame);

        deathPanel.SetActive(false);
    }

    void CreateButton(
        Transform parent,
        string label,
        Vector2 position,
        UnityEngine.Events.UnityAction action)
    {
        GameObject buttonObject = CreateUI(label + " Button", parent);

        Image image = buttonObject.AddComponent<Image>();
        image.color = new Color(0.15f, 0.17f, 0.21f, 1f);

        Button button = buttonObject.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(action);

        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.15f, 0.17f, 0.21f);
        colors.highlightedColor = new Color(0.3f, 0.08f, 0.1f);
        colors.pressedColor = new Color(0.55f, 0.08f, 0.1f);
        button.colors = colors;

        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(320f, 58f);

        GameObject textObject = CreateUI("Button Text", buttonObject.transform);
        Text text = textObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.text = label;
        text.fontSize = 22;
        text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;

        RectTransform textRect = textObject.GetComponent<RectTransform>();
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
    }

    void RestartGame()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void QuitGame()
    {
        Time.timeScale = 1f;
        Application.Quit();
        Debug.Log("Oyundan çıkış istendi.");
    }
}
