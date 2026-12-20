using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using UnityEngine.EventSystems;
using UnityEngine.Events;

public class TitanPauseMenu : MonoBehaviour
{
    public static bool IsLocalPaused { get; private set; }

    private GameObject menuPanel;
    private GameObject settingsPanel;
    private Canvas menuCanvas;
    private Button restartButton;
    private Button mainMenuButton;
    private Text sensitivityText;
    private Slider sensitivitySlider;
    private Text masterVolumeText;
    private Text musicVolumeText;
    private Text effectsVolumeText;
    private Slider masterVolumeSlider;
    private Slider musicVolumeSlider;
    private Slider effectsVolumeSlider;
    private TitanPlayerController player;
    private EventSystem eventSystem;
    private Font uiFont;
    private TitanMobileControls mobileControls;
    private bool isMobile;
    private bool isPaused;
    private bool waitingForKey;
    private float previousTimeScale = 1f;
    private TitanKeybinds.Action waitingAction;
    private Text waitingText;
    private readonly Dictionary<TitanKeybinds.Action, Text> bindingTexts = new Dictionary<TitanKeybinds.Action, Text>();
    private const string SensitivityKey = "TitanMouseSensitivity";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStaticPauseState()
    {
        IsLocalPaused = false;
    }

    void Start()
    {
        TitanKeybinds.Load();
        isMobile = Application.isMobilePlatform;
        player = ResolveLocalPlayer();
        uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (isMobile)
            mobileControls = TitanMobileControls.EnsureCreated();

        EnsureMenuUi();

        if (!isMobile && !AOTGameRuntime.IsMenuOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    TitanPlayerController ResolveLocalPlayer()
    {
        TitanPlayerController local = GetComponent<TitanPlayerController>();
        if (local != null) return local;
        if (AOTMultiplayer.IsConnected && AOTMultiplayer.LocalPlayer != null)
            return AOTMultiplayer.LocalPlayer;
        return FindAnyObjectByType<TitanPlayerController>();
    }

    void EnsureMenuUi()
    {
        EnsureEventSystem();
        if (menuCanvas != null && menuPanel != null && settingsPanel != null)
            return;

        if (menuCanvas != null)
            Destroy(menuCanvas.gameObject);

        bindingTexts.Clear();
        menuCanvas = CreateCanvas();
        CreateMenu();
        CreateSettings();
        menuPanel.SetActive(false);
        settingsPanel.SetActive(false);

        if (player == null)
            player = ResolveLocalPlayer();
        float sensitivity = Mathf.Clamp(PlayerPrefs.GetFloat(SensitivityKey, 2f), 0.2f, 10f);
        if (player != null)
            player.mouseSensitivity = sensitivity;
        sensitivitySlider.SetValueWithoutNotify(sensitivity);
        UpdateSensitivityText(sensitivity);
        sensitivitySlider.onValueChanged.AddListener(ApplySensitivity);
    }

    void Update()
    {
        if (isMobile || AOTGameRuntime.IsMenuOpen)
            return;

        if (menuCanvas == null || menuPanel == null || settingsPanel == null)
            EnsureMenuUi();

        if (waitingForKey)
        {
            CaptureKey();
            return;
        }

        if (!Input.GetKeyDown(KeyCode.Escape))
            return;

        if (!isPaused)
            PauseGame();
        else if (settingsPanel.activeSelf)
        {
            settingsPanel.SetActive(false);
            menuPanel.SetActive(true);
        }
        else
            ResumeGame();
    }

    void EnsureEventSystem()
    {
        eventSystem = FindAnyObjectByType<EventSystem>();
        if (eventSystem == null)
        {
            GameObject obj = new GameObject("EventSystem");
            eventSystem = obj.AddComponent<EventSystem>();
        }

        foreach (BaseInputModule module in eventSystem.GetComponents<BaseInputModule>())
            if (module != null) module.enabled = false;

        StandaloneInputModule standalone = eventSystem.GetComponent<StandaloneInputModule>();
        if (standalone == null)
            standalone = eventSystem.gameObject.AddComponent<StandaloneInputModule>();
        standalone.enabled = true;
        eventSystem.enabled = true;
    }

    Canvas CreateCanvas()
    {
        GameObject obj = new GameObject("Pause Menu Canvas");
        Canvas canvas = obj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        CanvasScaler scaler = obj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        obj.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    void CreateMenu()
    {
        menuPanel = CreatePanel(menuCanvas.transform, "Pause Panel", new Color(0.04f, 0.05f, 0.08f, 0.94f));
        CreateText(menuPanel.transform, "DURAKLATILDI", new Vector2(0, 280), new Vector2(600, 90), 48);
        CreateButton(menuPanel.transform, "Devam Et", new Vector2(0, 150), ResumeGame);
        CreateButton(menuPanel.transform, "Ayarlar", new Vector2(0, 55), OpenSettings);
        restartButton = CreateButton(menuPanel.transform, "Yeniden Başlat", new Vector2(0, -40), RestartGame).GetComponentInParent<Button>();
        mainMenuButton = CreateButton(menuPanel.transform, "Ana Menüye Dön", new Vector2(0, -135), ReturnToMainMenu).GetComponentInParent<Button>();
        CreateButton(menuPanel.transform, "Oyundan Çık", new Vector2(0, -230), QuitGame);
    }

    void UpdateHostOnlyButtons()
    {
        bool canControlSession = !AOTMultiplayer.IsConnected || AOTMultiplayer.IsHost;
        if (restartButton != null) restartButton.interactable = canControlSession;
        if (mainMenuButton != null) mainMenuButton.interactable = canControlSession;
    }

    void CreateSettings()
    {
        settingsPanel = CreatePanel(menuCanvas.transform, "Settings Panel", new Color(0.04f, 0.05f, 0.08f, 0.97f));
        CreateText(settingsPanel.transform, "AYARLAR", new Vector2(0, 450), new Vector2(600, 70), 42);

        if (isMobile)
        {
            masterVolumeSlider = CreateVolumeControl(settingsPanel.transform, "GENEL SES",
                new Vector2(0, 365), new Vector2(0, 320), AOTAudioSettings.Master, ApplyMasterVolume, 500f, out masterVolumeText);
            musicVolumeSlider = CreateVolumeControl(settingsPanel.transform, "MÜZİK SESİ",
                new Vector2(0, 260), new Vector2(0, 215), AOTAudioSettings.Music, ApplyMusicVolume, 500f, out musicVolumeText);
            effectsVolumeSlider = CreateVolumeControl(settingsPanel.transform, "EFEKT SESİ",
                new Vector2(0, 155), new Vector2(0, 110), AOTAudioSettings.Effects, ApplyEffectsVolume, 500f, out effectsVolumeText);
            CreateText(settingsPanel.transform, "Kamera Hassasiyeti", new Vector2(0, 55), new Vector2(500, 35), 22);
            sensitivitySlider = CreateSlider(settingsPanel.transform, new Vector2(0, 10));
            sensitivityText = CreateText(settingsPanel.transform, "", new Vector2(0, -30), new Vector2(400, 30), 18);
            CreateText(settingsPanel.transform,
                "Ekrandaki kontrol butonlarının yerini değiştirebilirsin.",
                new Vector2(0, -100), new Vector2(1000, 45), 18);
            CreateButton(settingsPanel.transform, "Mobil Tuş Yerleşimini Düzenle", new Vector2(0, -160), BeginMobileLayoutEditing);
            CreateText(settingsPanel.transform,
                "Düzenleme ekranında butonları sürükle, ardından Kaydet'e bas.",
                new Vector2(0, -215), new Vector2(1000, 40), 16);
            CreateButton(settingsPanel.transform, "Geri", new Vector2(0, -285), BackToMenu);
            return;
        }

        masterVolumeSlider = CreateVolumeControl(settingsPanel.transform, "GENEL SES",
            new Vector2(-570, 375), new Vector2(-570, 325), AOTAudioSettings.Master, ApplyMasterVolume, 340f, out masterVolumeText);
        musicVolumeSlider = CreateVolumeControl(settingsPanel.transform, "MÜZİK SESİ",
            new Vector2(-190, 375), new Vector2(-190, 325), AOTAudioSettings.Music, ApplyMusicVolume, 340f, out musicVolumeText);
        effectsVolumeSlider = CreateVolumeControl(settingsPanel.transform, "EFEKT SESİ",
            new Vector2(190, 375), new Vector2(190, 325), AOTAudioSettings.Effects, ApplyEffectsVolume, 340f, out effectsVolumeText);
        CreateText(settingsPanel.transform, "Fare Hassasiyeti", new Vector2(570, 375), new Vector2(340, 35), 20);
        sensitivitySlider = CreateSlider(settingsPanel.transform, new Vector2(570, 325), 0.2f, 10f, 340f);
        sensitivityText = CreateText(settingsPanel.transform, "", new Vector2(570, 280), new Vector2(340, 30), 18);

        CreateText(settingsPanel.transform, "TUŞ ATAMALARI", new Vector2(0, 220), new Vector2(500, 45), 28);
        CreateText(settingsPanel.transform, "Butona tıkla, ardından yeni tuşa bas. İptal: ESC", new Vector2(0, 175), new Vector2(1000, 35), 18);
        CreateRebindButton(TitanKeybinds.Action.Forward, "İleri", new Vector2(-210, 110));
        CreateRebindButton(TitanKeybinds.Action.Backward, "Geri", new Vector2(210, 110));
        CreateRebindButton(TitanKeybinds.Action.Left, "Sola", new Vector2(-210, 30));
        CreateRebindButton(TitanKeybinds.Action.Right, "Sağa", new Vector2(210, 30));
        CreateRebindButton(TitanKeybinds.Action.Jump, "Zıplama", new Vector2(-210, -50));
        CreateRebindButton(TitanKeybinds.Action.LeftHook, "Sol kanca", new Vector2(210, -50));
        CreateRebindButton(TitanKeybinds.Action.RightHook, "Sağ kanca", new Vector2(-210, -130));
        CreateRebindButton(TitanKeybinds.Action.Attack, "Saldırı", new Vector2(210, -130));
        CreateRebindButton(TitanKeybinds.Action.Reload, "Manuel yenileme", new Vector2(-210, -205));
        waitingText = CreateText(settingsPanel.transform, "", new Vector2(0, -255), new Vector2(800, 35), 20);
        CreateButton(settingsPanel.transform, "Geri", new Vector2(0, -315), BackToMenu);
    }

    GameObject CreatePanel(Transform parent, string objectName, Color color)
    {
        GameObject panel = new GameObject(objectName);
        panel.transform.SetParent(parent, false);
        RectTransform rect = panel.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        Image image = panel.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = true;
        return panel;
    }

    Text CreateText(Transform parent, string content, Vector2 position, Vector2 size, int fontSize)
    {
        GameObject obj = new GameObject("Text");
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Text text = obj.AddComponent<Text>();
        text.text = content;
        text.font = uiFont;
        if (text.font == null)
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    Text CreateButton(Transform parent, string label, Vector2 position, UnityAction action)
    {
        GameObject obj = new GameObject(label);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        float buttonWidth = isMobile ? 520f : 360f;
        rect.sizeDelta = new Vector2(buttonWidth, 70);
        Image image = obj.AddComponent<Image>();
        image.color = new Color(0.12f, 0.3f, 0.48f, 1f);
        image.raycastTarget = true;
        Button button = obj.AddComponent<Button>();
        button.targetGraphic = image;
        button.interactable = true;
        button.transition = Selectable.Transition.ColorTint;
        button.onClick.AddListener(action);
        ColorBlock colors = button.colors;
        colors.normalColor = new Color(0.12f, 0.3f, 0.48f, 1f);
        colors.highlightedColor = new Color(0.2f, 0.48f, 0.72f, 1f);
        colors.pressedColor = new Color(0.08f, 0.22f, 0.36f, 1f);
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;
        return CreateText(obj.transform, label, Vector2.zero, new Vector2(buttonWidth - 20f, 60), 25);
    }

    void CreateRebindButton(TitanKeybinds.Action action, string label, Vector2 position)
    {
        Text text = CreateButton(settingsPanel.transform, label + ": " + TitanKeybinds.Get(action), position, () => BeginRebind(action));
        bindingTexts[action] = text;
    }

    void BeginRebind(TitanKeybinds.Action action)
    {
        waitingForKey = true;
        waitingAction = action;
        if (waitingText != null) waitingText.text = "Yeni tuşa bas... (ESC ile iptal)";
        if (eventSystem != null) eventSystem.SetSelectedGameObject(null);
    }

    void CaptureKey()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            waitingForKey = false;
            if (waitingText != null) waitingText.text = "Tuş ataması iptal edildi.";
            return;
        }

        foreach (KeyCode key in System.Enum.GetValues(typeof(KeyCode)))
        {
            if (key == KeyCode.None || key == KeyCode.Escape || (key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6))
                continue;
            if (!Input.GetKeyDown(key)) continue;
            TitanKeybinds.Set(waitingAction, key);
            FinishRebind();
            return;
        }

        bool isAttack = waitingAction == TitanKeybinds.Action.Attack;
        bool isHook = waitingAction == TitanKeybinds.Action.LeftHook || waitingAction == TitanKeybinds.Action.RightHook;
        if (isAttack || isHook)
        {
            int firstButton = isAttack ? 0 : 3;
            for (int i = firstButton; i <= 6; i++)
            {
                if (!Input.GetMouseButtonDown(i)) continue;
                KeyCode key = (KeyCode)((int)KeyCode.Mouse0 + i);
                TitanKeybinds.Set(waitingAction, key);
                FinishRebind();
                return;
            }
        }
    }

    void FinishRebind()
    {
        waitingForKey = false;
        PlayerPrefs.Save();
        RefreshBindingTexts();
        if (waitingText != null) waitingText.text = "Tuş ataması kaydedildi.";
    }

    void RefreshBindingTexts()
    {
        foreach (var pair in bindingTexts)
            pair.Value.text = GetActionLabel(pair.Key) + ": " + TitanKeybinds.Get(pair.Key);
    }

    string GetActionLabel(TitanKeybinds.Action action)
    {
        switch (action)
        {
            case TitanKeybinds.Action.Forward: return "İleri";
            case TitanKeybinds.Action.Backward: return "Geri";
            case TitanKeybinds.Action.Left: return "Sola";
            case TitanKeybinds.Action.Right: return "Sağa";
            case TitanKeybinds.Action.Jump: return "Zıplama";
            case TitanKeybinds.Action.LeftHook: return "Sol kanca";
            case TitanKeybinds.Action.RightHook: return "Sağ kanca";
            case TitanKeybinds.Action.Attack: return "Saldırı";
            case TitanKeybinds.Action.Reload: return "Manuel yenileme";
            default: return action.ToString();
        }
    }

    Slider CreateVolumeControl(Transform parent, string label, Vector2 labelPosition, Vector2 sliderPosition,
        float initialValue, UnityAction<float> onChanged, float width, out Text valueText)
    {
        Text labelText = CreateText(parent, label + "  " + Mathf.RoundToInt(initialValue * 100f) + "%",
            labelPosition, new Vector2(width, 34f), 20);
        valueText = labelText;
        Slider slider = CreateSlider(parent, sliderPosition, 0f, 1f, width, label + " Slider");
        slider.SetValueWithoutNotify(Mathf.Clamp01(initialValue));
        slider.onValueChanged.AddListener(value =>
        {
            labelText.text = label + "  " + Mathf.RoundToInt(value * 100f) + "%";
            onChanged.Invoke(value);
        });
        return slider;
    }

    Slider CreateSlider(Transform parent, Vector2 position, float minValue = 0.2f,
        float maxValue = 10f, float width = 420f, string sliderName = "Sensitivity Slider")
    {
        GameObject obj = new GameObject(sliderName);
        obj.transform.SetParent(parent, false);
        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(width, 30);

        GameObject background = new GameObject("Background");
        background.transform.SetParent(obj.transform, false);
        RectTransform bgRect = background.AddComponent<RectTransform>();
        bgRect.anchorMin = Vector2.zero; bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero; bgRect.offsetMax = Vector2.zero;
        Image bgImage = background.AddComponent<Image>(); bgImage.color = Color.gray;

        GameObject fillArea = new GameObject("Fill Area");
        fillArea.transform.SetParent(obj.transform, false);
        RectTransform fillAreaRect = fillArea.AddComponent<RectTransform>();
        fillAreaRect.anchorMin = Vector2.zero; fillAreaRect.anchorMax = Vector2.one;
        fillAreaRect.offsetMin = new Vector2(5, 5); fillAreaRect.offsetMax = new Vector2(-5, -5);

        GameObject fill = new GameObject("Fill");
        fill.transform.SetParent(fillArea.transform, false);
        RectTransform fillRect = fill.AddComponent<RectTransform>();
        fillRect.anchorMin = Vector2.zero; fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = Vector2.zero; fillRect.offsetMax = Vector2.zero;
        Image fillImage = fill.AddComponent<Image>(); fillImage.color = new Color(0.2f, 0.7f, 1f);

        GameObject handle = new GameObject("Handle");
        handle.transform.SetParent(obj.transform, false);
        RectTransform handleRect = handle.AddComponent<RectTransform>();
        handleRect.anchorMin = handleRect.anchorMax = new Vector2(0f, 0.5f);
        handleRect.pivot = new Vector2(0.5f, 0.5f);
        handleRect.sizeDelta = new Vector2(24, 36);
        Image handleImage = handle.AddComponent<Image>(); handleImage.color = Color.white;

        Slider slider = obj.AddComponent<Slider>();
        slider.minValue = minValue; slider.maxValue = maxValue; slider.wholeNumbers = false;
        slider.direction = Slider.Direction.LeftToRight;
        slider.fillRect = fillRect; slider.handleRect = handleRect;
        slider.targetGraphic = handleImage; slider.transition = Selectable.Transition.None;
        return slider;
    }

    void ApplySensitivity(float value)
    {
        if (player == null) player = ResolveLocalPlayer();
        if (player != null) player.mouseSensitivity = value;
        PlayerPrefs.SetFloat(SensitivityKey, value);
        UpdateSensitivityText(value);
    }

    void ApplyMasterVolume(float value) => SaveAudioVolume("AOT_MasterVolume", value);
    void ApplyMusicVolume(float value) => SaveAudioVolume("AOT_MusicVolume", value);
    void ApplyEffectsVolume(float value) => SaveAudioVolume("AOT_EffectsVolume", value);

    void SaveAudioVolume(string key, float value)
    {
        PlayerPrefs.SetFloat(key, Mathf.Clamp01(value));
        PlayerPrefs.Save();
        AOTGameRuntime.RefreshAudioSettings();
    }

    void UpdateSensitivityText(float value)
    {
        if (sensitivityText != null) sensitivityText.text = value.ToString("F1");
    }

    public void OpenFromMobile()
    {
        if (!isMobile || menuPanel == null)
            return;
        if (!isPaused)
            PauseGame();
        else if (settingsPanel.activeSelf)
        {
            settingsPanel.SetActive(false);
            menuPanel.SetActive(true);
        }
        else
            ResumeGame();
    }

    void BeginMobileLayoutEditing()
    {
        if (!isMobile)
            return;
        if (mobileControls == null)
            mobileControls = TitanMobileControls.EnsureCreated();
        menuPanel.SetActive(false);
        settingsPanel.SetActive(false);
        if (mobileControls != null)
            mobileControls.BeginLayoutEditing();
    }

    public void OnMobileLayoutEditFinished()
    {
        if (!isMobile || settingsPanel == null)
            return;
        settingsPanel.SetActive(true);
        menuPanel.SetActive(false);
        isPaused = true;
    }

    void PauseGame()
    {
        EnsureMenuUi();
        isPaused = true;
        IsLocalPaused = true;
        if (!AOTMultiplayer.IsConnected)
        {
            previousTimeScale = Time.timeScale;
            Time.timeScale = 0f;
        }
        UpdateHostOnlyButtons();
        settingsPanel.SetActive(false);
        menuPanel.SetActive(true);
        if (!isMobile)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }
        if (eventSystem != null) eventSystem.SetSelectedGameObject(null);
    }

    public void ResumeGame()
    {
        waitingForKey = false;
        isPaused = false;
        IsLocalPaused = false;
        if (!AOTMultiplayer.IsConnected)
            Time.timeScale = previousTimeScale <= 0f ? 1f : previousTimeScale;
        if (menuPanel != null) menuPanel.SetActive(false);
        if (settingsPanel != null) settingsPanel.SetActive(false);
        if (!isMobile && !AOTGameRuntime.IsMenuOpen)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        if (eventSystem != null) eventSystem.SetSelectedGameObject(null);
    }

    void OpenSettings()
    {
        menuPanel.SetActive(false);
        settingsPanel.SetActive(true);
    }

    void BackToMenu()
    {
        waitingForKey = false;
        settingsPanel.SetActive(false);
        menuPanel.SetActive(true);
    }

    void ReturnToMainMenu()
    {
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost)
            return;

        waitingForKey = false;
        isPaused = false;
        IsLocalPaused = false;
        AOTProgression.CancelMission();
        PlayerPrefs.Save();
        if (AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost)
        {
            var manager = Unity.Netcode.NetworkManager.Singleton;
            if (manager != null && manager.SceneManager != null)
            {
                if (menuPanel != null) menuPanel.SetActive(false);
                if (settingsPanel != null) settingsPanel.SetActive(false);
                manager.SceneManager.LoadScene("AOTMenu", LoadSceneMode.Single);
                return;
            }
        }
        Time.timeScale = 1f;
        SceneManager.LoadScene("AOTMenu");
    }

    void RestartGame()
    {
        if (AOTMultiplayer.IsConnected && !AOTMultiplayer.IsHost)
            return;

        waitingForKey = false;
        isPaused = false;
        IsLocalPaused = false;
        if (AOTMultiplayer.IsConnected && AOTMultiplayer.IsHost)
        {
            if (menuPanel != null) menuPanel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(false);
            AOTMultiplayer.StartSharedMission(AOTProgression.SelectedMission);
            return;
        }
        AOTProgression.BeginMission(AOTProgression.SelectedMission);
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void QuitGame()
    {
        PlayerPrefs.Save();
        isPaused = false;
        IsLocalPaused = false;
        if (!AOTMultiplayer.IsConnected)
            Time.timeScale = 1f;
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    void OnDestroy()
    {
        if (isPaused)
            IsLocalPaused = false;
        if (!AOTMultiplayer.IsConnected)
            Time.timeScale = 1f;
        if (menuCanvas != null)
            Destroy(menuCanvas.gameObject);
    }
}
