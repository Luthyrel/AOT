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
    private bool isPaused;
    private bool waitingForKey;
    private int rebindArmedFrame = -1;
    private float previousTimeScale = 1f;
    private TitanKeybinds.Action waitingAction;
    private Text waitingText;
    private Text renderDistanceButtonText;
    private Text particleButtonText;
    private Text shadowButtonText;
    private Text msaaButtonText;
    private Text textureButtonText;
    private Text renderScaleButtonText;
    private GameObject generalTabPanel;
    private GameObject graphicsTabPanel;
    private GameObject controlsTabPanel;
    private Image tabGeneralBg;
    private Image tabGraphicsBg;
    private Image tabControlsBg;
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
        player = ResolveLocalPlayer();
        uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        EnsureMenuUi();

        if (!AOTGameRuntime.IsMenuOpen)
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
        if (AOTGameRuntime.IsMenuOpen)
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
        settingsPanel = CreatePanel(menuCanvas.transform, "Settings Panel", new Color(0.04f, 0.05f, 0.08f, 0.985f));
        CreateText(settingsPanel.transform, "AYARLAR", new Vector2(0, 430), new Vector2(600, 70), 46);

        // Top tab bar: GENEL | GÖRÜNTÜ | TUŞLAR
        Text tGen = CreateButton(settingsPanel.transform, "GENEL", new Vector2(-380, 345), () => ShowSettingsTab(0));
        Text tGfx = CreateButton(settingsPanel.transform, "GÖRÜNTÜ", new Vector2(0, 345), () => ShowSettingsTab(1));
        Text tKey = CreateButton(settingsPanel.transform, "TUŞLAR", new Vector2(380, 345), () => ShowSettingsTab(2));
        tabGeneralBg = tGen.transform.parent.GetComponent<Image>();
        tabGraphicsBg = tGfx.transform.parent.GetComponent<Image>();
        tabControlsBg = tKey.transform.parent.GetComponent<Image>();

        // Tab 0: GENEL (audio & sensitivity stacked cleanly centered)
        generalTabPanel = CreateSubContainer(settingsPanel.transform, "General Tab");
        masterVolumeSlider = CreateVolumeControl(generalTabPanel.transform, "GENEL SES",
            new Vector2(0, 230), new Vector2(0, 185), AOTAudioSettings.Master, ApplyMasterVolume, 520f, out masterVolumeText);
        musicVolumeSlider = CreateVolumeControl(generalTabPanel.transform, "MÜZİK SESİ",
            new Vector2(0, 120), new Vector2(0, 75), AOTAudioSettings.Music, ApplyMusicVolume, 520f, out musicVolumeText);
        effectsVolumeSlider = CreateVolumeControl(generalTabPanel.transform, "EFEKT SESİ",
            new Vector2(0, 10), new Vector2(0, -35), AOTAudioSettings.Effects, ApplyEffectsVolume, 520f, out effectsVolumeText);
        CreateText(generalTabPanel.transform, "FARE HASSASİYETİ", new Vector2(0, -100), new Vector2(520, 35), 22);
        sensitivitySlider = CreateSlider(generalTabPanel.transform, new Vector2(0, -145), 0.2f, 10f, 520f);
        sensitivityText = CreateText(generalTabPanel.transform, "", new Vector2(0, -188), new Vector2(340, 30), 20);

        // Tab 1: GÖRÜNTÜ (Render Distance + Performance/Graphics options)
        graphicsTabPanel = CreateSubContainer(settingsPanel.transform, "Graphics Tab");
        CreateText(graphicsTabPanel.transform, "GÖRÜŞ MESAFESİ (1: 60m • 2: 110m • 3: 180m • 4: 280m • 5: 450m)", new Vector2(0, 260), new Vector2(960, 34), 19);
        renderDistanceButtonText = CreateButton(graphicsTabPanel.transform, FormatRenderDistanceLabel(), new Vector2(0, 200), CycleRenderDistance);
        particleButtonText = CreateButton(graphicsTabPanel.transform, FormatParticleLabel(), new Vector2(-215, 105), CycleParticleQuality);
        shadowButtonText = CreateButton(graphicsTabPanel.transform, FormatShadowLabel(), new Vector2(215, 105), CycleShadowQuality);
        msaaButtonText = CreateButton(graphicsTabPanel.transform, FormatMsaaLabel(), new Vector2(-215, 20), CycleMsaaLevel);
        textureButtonText = CreateButton(graphicsTabPanel.transform, FormatTextureLabel(), new Vector2(215, 20), CycleTextureQuality);
        renderScaleButtonText = CreateButton(graphicsTabPanel.transform, FormatRenderScaleLabel(), new Vector2(0, -65), CycleRenderScale);
        CreateText(graphicsTabPanel.transform, "Çözünürlük ölçeği sadece 3B dünyayı etkiler; menüler ve yazılar net kalır.", new Vector2(0, -145), new Vector2(960, 32), 18);

        // Tab 2: TUŞLAR (clean 2-column keybind grid)
        controlsTabPanel = CreateSubContainer(settingsPanel.transform, "Controls Tab");
        CreateText(controlsTabPanel.transform, "Butona tıkla, ardından yeni tuşa bas. İptal: ESC", new Vector2(0, 255), new Vector2(900, 36), 20);
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.Forward, "İleri", new Vector2(-215, 190));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.Backward, "Geri", new Vector2(215, 190));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.Left, "Sola", new Vector2(-215, 112));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.Right, "Sağa", new Vector2(215, 112));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.Jump, "Zıplama", new Vector2(-215, 34));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.LeftHook, "Sol kanca", new Vector2(215, 34));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.RightHook, "Sağ kanca", new Vector2(-215, -44));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.Attack, "Saldırı", new Vector2(215, -44));
        CreateRebindButton(controlsTabPanel.transform, TitanKeybinds.Action.Reload, "Manuel yenileme", new Vector2(0, -122));
        waitingText = CreateText(controlsTabPanel.transform, "", new Vector2(0, -190), new Vector2(800, 35), 20);

        CreateButton(settingsPanel.transform, "Geri", new Vector2(0, -265), BackToMenu);
        ShowSettingsTab(0);
    }

    GameObject CreateSubContainer(Transform parent, string objectName)
    {
        GameObject go = new GameObject(objectName);
        go.transform.SetParent(parent, false);
        RectTransform rect = go.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        return go;
    }

    void ShowSettingsTab(int tabIndex)
    {
        waitingForKey = false;
        if (waitingText != null) waitingText.text = "";
        if (generalTabPanel != null) generalTabPanel.SetActive(tabIndex == 0);
        if (graphicsTabPanel != null) graphicsTabPanel.SetActive(tabIndex == 1);
        if (controlsTabPanel != null) controlsTabPanel.SetActive(tabIndex == 2);

        Color activeCol = new Color(0.76f, 0.54f, 0.16f, 1f);
        Color normalCol = new Color(0.12f, 0.3f, 0.48f, 1f);
        if (tabGeneralBg != null) tabGeneralBg.color = tabIndex == 0 ? activeCol : normalCol;
        if (tabGraphicsBg != null) tabGraphicsBg.color = tabIndex == 1 ? activeCol : normalCol;
        if (tabControlsBg != null) tabControlsBg.color = tabIndex == 2 ? activeCol : normalCol;
    }

    void CreateRebindButton(Transform parent, TitanKeybinds.Action action, string label, Vector2 position)
    {
        Text text = CreateButton(parent, label + ": " + TitanKeybinds.Get(action), position, () => BeginRebind(action));
        bindingTexts[action] = text;
    }

    static string FormatRenderDistanceLabel()
    {
        return $"Görüş Mesafesi: {AOTGameRuntime.RenderDistanceLevel} ({Mathf.RoundToInt(AOTGameRuntime.CurrentRenderDistanceMeters)}m)";
    }

    static string FormatParticleLabel()
    {
        return $"Parçacık / Buhar: {AOTGameRuntime.ParticleQualityLabels[AOTGameRuntime.ParticleQualityLevel]}";
    }

    static string FormatShadowLabel()
    {
        return $"Gölge Kalitesi: {AOTGameRuntime.ShadowQualityLabels[AOTGameRuntime.ShadowQualityLevel]}";
    }

    static string FormatMsaaLabel()
    {
        return $"MSAA: {AOTGameRuntime.MsaaLevelLabels[AOTGameRuntime.MsaaLevel]}";
    }

    static string FormatTextureLabel()
    {
        return $"Doku Kalitesi: {AOTGameRuntime.TextureQualityLabels[AOTGameRuntime.TextureQualityLevel]}";
    }

    static string FormatRenderScaleLabel()
    {
        return $"Çözünürlük Ölçeği: %{Mathf.RoundToInt(AOTGameRuntime.CurrentRenderScale * 100f)}";
    }

    void CycleRenderDistance()
    {
        int next = AOTGameRuntime.RenderDistanceLevel + 1;
        if (next > AOTGameRuntime.RenderDistancePresets.Length) next = 1;
        AOTGameRuntime.RenderDistanceLevel = next;
        if (renderDistanceButtonText != null)
            renderDistanceButtonText.text = FormatRenderDistanceLabel();
    }

    void CycleParticleQuality()
    {
        AOTGameRuntime.ParticleQualityLevel = (AOTGameRuntime.ParticleQualityLevel + 1) % AOTGameRuntime.ParticleQualityLabels.Length;
        if (particleButtonText != null)
            particleButtonText.text = FormatParticleLabel();
    }

    void CycleShadowQuality()
    {
        AOTGameRuntime.ShadowQualityLevel = (AOTGameRuntime.ShadowQualityLevel + 1) % AOTGameRuntime.ShadowQualityLabels.Length;
        if (shadowButtonText != null)
            shadowButtonText.text = FormatShadowLabel();
    }

    void CycleMsaaLevel()
    {
        AOTGameRuntime.MsaaLevel = (AOTGameRuntime.MsaaLevel + 1) % AOTGameRuntime.MsaaSamplePresets.Length;
        if (msaaButtonText != null)
            msaaButtonText.text = FormatMsaaLabel();
    }

    void CycleTextureQuality()
    {
        AOTGameRuntime.TextureQualityLevel = (AOTGameRuntime.TextureQualityLevel + 1) % AOTGameRuntime.TextureQualityLabels.Length;
        if (textureButtonText != null)
            textureButtonText.text = FormatTextureLabel();
    }

    void CycleRenderScale()
    {
        AOTGameRuntime.RenderScaleLevel = (AOTGameRuntime.RenderScaleLevel + 1) % AOTGameRuntime.RenderScalePresets.Length;
        if (renderScaleButtonText != null)
            renderScaleButtonText.text = FormatRenderScaleLabel();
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
        float buttonWidth = 360f;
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
        rebindArmedFrame = Time.frameCount;
        waitingAction = action;
        if (waitingText != null) waitingText.text = "Yeni tuşa bas... (ESC ile iptal)";
        if (eventSystem != null) eventSystem.SetSelectedGameObject(null);
    }

    void CaptureKey()
    {
        if (Time.frameCount <= rebindArmedFrame)
            return;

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
            for (int i = 0; i <= 6; i++)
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
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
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
        if (!AOTGameRuntime.IsMenuOpen)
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
            if (menuPanel != null) menuPanel.SetActive(false);
            if (settingsPanel != null) settingsPanel.SetActive(false);
            AOTMultiplayer.LeavePartyFromPause();
            return;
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
