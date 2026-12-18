
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public sealed class TitanMobileControls : MonoBehaviour
{
    public enum MoveDirection { Forward, Backward, Left, Right }
    public enum ActionButton { Jump, Attack, LeftHook, RightHook, Pause, Reload }

    public static TitanMobileControls Instance { get; private set; }
    public static bool IsMobileBuild => Application.isMobilePlatform;

    public Vector2 MovementInput { get; private set; }
    public bool IsEditingLayout { get; private set; }

    private Canvas canvas;
    private RectTransform canvasRect;
    private RectTransform joystickBase;
    private RectTransform joystickKnob;
    private const float JoystickRadius = 55f;
    private TitanPauseMenu pauseMenu;
    private Button finishEditButton;
    private Button resetLayoutButton;
    private GameObject editBar;
    private bool hudCreated;

    private Vector2 pendingLookDelta;
    private int pendingLookFrame = -1;

    private readonly bool[] movementHeld = new bool[4];
    private bool jumpPressed;
    private bool jumpHeld;
    private bool jumpDoubleTap;
    private float lastJumpTapTime = -10f;

    private bool attackPressed;
    private bool reloadPressed;
    private bool leftHookHeld;
    private bool rightHookHeld;
    private bool leftHookPressed;
    private bool rightHookPressed;
    private bool leftHookReleased;
    private bool rightHookReleased;

    private const string LayoutKeyPrefix = "TitanMobileLayout_";
    private const float DoubleTapWindow = 0.32f;

    private readonly float[] lastDirectionTap = { -10f, -10f, -10f, -10f };
    private readonly bool[] directionDoubleTap = new bool[4];
    private readonly bool[] directionWasActive = new bool[4];

    private void Awake()
    {
        if (!Application.isMobilePlatform)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        Screen.autorotateToPortrait = false;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = true;
        Screen.autorotateToLandscapeRight = true;
        Screen.orientation = ScreenOrientation.LandscapeLeft;
    }

    private IEnumerator Start()
    {
        yield return null;
        yield return new WaitForEndOfFrame();

        if (this == null || !Application.isMobilePlatform)
            yield break;

        Canvas.ForceUpdateCanvases();
        CreateCanvasAndHUD();
        Canvas.ForceUpdateCanvases();
        ResetLayout();
    }

    public static TitanMobileControls EnsureCreated()
    {
        if (!Application.isMobilePlatform)
            return null;

        if (Instance != null)
            return Instance;

        GameObject obj = new GameObject("Titan Mobile Controls");
        return obj.AddComponent<TitanMobileControls>();
    }

    private void Update()
    {
        if (pendingLookFrame >= 0 &&
            Time.frameCount - pendingLookFrame > 1)
        {
            pendingLookDelta = Vector2.zero;
            pendingLookFrame = -1;
        }
    }

    private void CreateCanvasAndHUD()
    {
        if (hudCreated)
            return;

        hudCreated = true;
        EnsureEventSystem();

        GameObject canvasObject = new GameObject("Titan Mobile HUD Canvas");
        canvasObject.transform.SetParent(transform, false);

        canvas = canvasObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 0.5f;

        canvasObject.AddComponent<GraphicRaycaster>();
        canvasRect = canvasObject.GetComponent<RectTransform>();

        GameObject lookSurface = new GameObject("Camera Swipe Area");
        lookSurface.transform.SetParent(canvasObject.transform, false);

        RectTransform lookRect = lookSurface.AddComponent<RectTransform>();
        lookRect.anchorMin = Vector2.zero;
        lookRect.anchorMax = Vector2.one;
        lookRect.offsetMin = Vector2.zero;
        lookRect.offsetMax = Vector2.zero;

        Image lookImage = lookSurface.AddComponent<Image>();
        lookImage.color = new Color(0f, 0f, 0f, 0f);
        lookImage.raycastTarget = true;

        MobileLookSurface look = lookSurface.AddComponent<MobileLookSurface>();
        look.owner = this;

        // Analog joystick: WASD butonları kaldırıldı.
        CreateJoystick();

        CreateActionButton(
            "Sol Kanca", ActionButton.LeftHook,
            new Vector2(-0.205f, -0.245f),
            new Vector2(124f, 124f), "Q",
            new Color(0.12f, 0.40f, 0.70f, 0.90f));

        CreateActionButton(
            "Sağ Kanca", ActionButton.RightHook,
            new Vector2(-0.205f, -0.435f),
            new Vector2(124f, 124f), "E",
            new Color(0.12f, 0.40f, 0.70f, 0.90f));

        CreateActionButton(
            "Kılıç", ActionButton.Attack,
            new Vector2(0.395f, -0.355f),
            new Vector2(158f, 158f), "SALDIRI",
            new Color(0.72f, 0.15f, 0.15f, 0.92f));

        CreateActionButton(
            "Zıpla", ActionButton.Jump,
            new Vector2(0.385f, -0.145f),
            new Vector2(124f, 124f), "ZIPLA",
            new Color(0.15f, 0.55f, 0.28f, 0.92f));

        CreateActionButton(
            "Yenile", ActionButton.Reload,
            new Vector2(0.215f, -0.155f),
            new Vector2(92f, 92f), "R",
            new Color(0.48f, 0.36f, 0.18f, 0.92f));

        CreateActionButton(
            "Ayarlar", ActionButton.Pause,
            new Vector2(-0.465f, 0.425f),
            new Vector2(90f, 90f), "⚙",
            new Color(0.08f, 0.10f, 0.15f, 0.95f));

        CreateMobileCrosshair();
        CreateEditBar(canvasObject.transform);

        ApplyDefaultLayout();
        SetEditBarVisible(false);

        Debug.Log(
            $"Titan HUD oluşturuldu. Ekran: {Screen.width}x{Screen.height}, " +
            $"Canvas: {canvasRect.rect.width}x{canvasRect.rect.height}");
    }

    private void CreateJoystick()
    {
        GameObject baseObject = new GameObject("Mobile Joystick");
        baseObject.transform.SetParent(canvas.transform, false);

        joystickBase = baseObject.AddComponent<RectTransform>();
        SetupMovableRect(joystickBase, new Vector2(-0.39f, -0.30f),
            new Vector2(190f, 190f), "joystick");

        Image baseImage = baseObject.AddComponent<Image>();
        baseImage.color = new Color(0.12f, 0.16f, 0.22f, 0.55f);
        baseImage.raycastTarget = true;

        MobileJoystickInput joystickInput =
            baseObject.AddComponent<MobileJoystickInput>();
        joystickInput.owner = this;

        MobileDragHandle dragHandle = baseObject.AddComponent<MobileDragHandle>();
        dragHandle.owner = this;

        GameObject knobObject = new GameObject("Joystick Knob");
        knobObject.transform.SetParent(baseObject.transform, false);

        joystickKnob = knobObject.AddComponent<RectTransform>();
        joystickKnob.anchorMin = joystickKnob.anchorMax = new Vector2(0.5f, 0.5f);
        joystickKnob.pivot = new Vector2(0.5f, 0.5f);
        joystickKnob.sizeDelta = new Vector2(78f, 78f);
        joystickKnob.anchoredPosition = Vector2.zero;

        Image knobImage = knobObject.AddComponent<Image>();
        knobImage.color = new Color(0.75f, 0.82f, 0.92f, 0.85f);
        knobImage.raycastTarget = false;
    }

    private void CreateMobileCrosshair()
    {
        GameObject crosshair = new GameObject("Mobile Crosshair");
        crosshair.transform.SetParent(canvas.transform, false);

        RectTransform root = crosshair.AddComponent<RectTransform>();
        root.anchorMin = root.anchorMax = new Vector2(0.5f, 0.5f);
        root.pivot = new Vector2(0.5f, 0.5f);
        root.anchoredPosition = Vector2.zero;
        root.sizeDelta = new Vector2(30f, 30f);

        // Dört ayrı parça: yazı fontuna bağlı olmayan sabit nişangâh.
        CreateCrosshairPart(root, "Üst", new Vector2(0f, 7f),
            new Vector2(2.5f, 8f));
        CreateCrosshairPart(root, "Alt", new Vector2(0f, -7f),
            new Vector2(2.5f, 8f));
        CreateCrosshairPart(root, "Sol", new Vector2(-7f, 0f),
            new Vector2(8f, 2.5f));
        CreateCrosshairPart(root, "Sağ", new Vector2(7f, 0f),
            new Vector2(8f, 2.5f));

        // Merkez noktası.
        CreateCrosshairPart(root, "Merkez", Vector2.zero,
            new Vector2(3f, 3f));
    }

    private void CreateCrosshairPart(
        Transform parent, string partName, Vector2 position, Vector2 size)
    {
        GameObject part = new GameObject(partName);
        part.transform.SetParent(parent, false);

        RectTransform rect = part.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        Image image = part.AddComponent<Image>();
        image.color = Color.white;
        image.raycastTarget = false;
    }

    private void CreateActionButton(
        string objectName,
        ActionButton action,
        Vector2 defaultNormalizedPosition,
        Vector2 size,
        string label,
        Color color)
    {
        GameObject obj = new GameObject(objectName);
        obj.transform.SetParent(canvas.transform, false);

        RectTransform rect = obj.AddComponent<RectTransform>();
        SetupMovableRect(rect, defaultNormalizedPosition, size, objectName);

        Image image = obj.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = true;

        Button button = obj.AddComponent<Button>();
        button.targetGraphic = image;
        button.transition = Selectable.Transition.None;

        Text text = CreateText(obj.transform, label, 24);
        text.raycastTarget = false;

        if (label == "⚙")
            text.fontSize = 44;

        if (label == "SALDIRI")
            text.fontSize = 22;

        MobileActionButton actionInput =
            obj.AddComponent<MobileActionButton>();
        actionInput.owner = this;
        actionInput.action = action;

        MobileDragHandle dragHandle =
            obj.AddComponent<MobileDragHandle>();
        dragHandle.owner = this;
    }

    private void CreateEditBar(Transform parent)
    {
        editBar = new GameObject("Mobile HUD Layout Edit Bar");
        editBar.transform.SetParent(parent, false);

        RectTransform barRect = editBar.AddComponent<RectTransform>();
        barRect.anchorMin = new Vector2(0.5f, 1f);
        barRect.anchorMax = new Vector2(0.5f, 1f);
        barRect.pivot = new Vector2(0.5f, 1f);
        barRect.anchoredPosition = new Vector2(0f, -18f);
        barRect.sizeDelta = new Vector2(650f, 92f);

        Image barImage = editBar.AddComponent<Image>();
        barImage.color = new Color(0.03f, 0.04f, 0.07f, 0.93f);

        CreateText(editBar.transform,
            "BUTONLARI SÜRÜKLEYEREK YERLEŞTİR",
            22, new Vector2(0f, -5f), new Vector2(630f, 34f));

        resetLayoutButton = CreateSmallButton(
            editBar.transform, "Varsayılan",
            new Vector2(-145f, -53f), ResetLayout);

        finishEditButton = CreateSmallButton(
            editBar.transform, "Bitti / Kaydet",
            new Vector2(145f, -53f), FinishLayoutEditing);
    }

    private Button CreateSmallButton(
        Transform parent, string title, Vector2 position,
        UnityEngine.Events.UnityAction callback)
    {
        GameObject obj = new GameObject(title);
        obj.transform.SetParent(parent, false);

        RectTransform rect = obj.AddComponent<RectTransform>();
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = new Vector2(250f, 38f);

        Image image = obj.AddComponent<Image>();
        image.color = new Color(0.12f, 0.32f, 0.50f, 1f);

        Button button = obj.AddComponent<Button>();
        button.targetGraphic = image;
        button.onClick.AddListener(callback);

        Text text = CreateText(obj.transform, title, 18);
        text.raycastTarget = false;

        return button;
    }

    private Text CreateText(
        Transform parent, string value, int fontSize,
        Vector2? position = null, Vector2? size = null)
    {
        GameObject textObject = new GameObject("Label");
        textObject.transform.SetParent(parent, false);

        RectTransform rect = textObject.AddComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        if (position.HasValue || size.HasValue)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position ?? Vector2.zero;
            rect.sizeDelta = size ?? new Vector2(400f, 60f);
        }

        Text text = textObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        if (text.font == null)
            text.font = Resources.GetBuiltinResource<Font>("Arial.ttf");

        text.text = value;
        text.fontSize = fontSize;
        text.alignment = TextAnchor.MiddleCenter;
        text.color = Color.white;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;

        return text;
    }

    private void SetupMovableRect(
        RectTransform rect, Vector2 normalizedPosition,
        Vector2 size, string layoutId)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;

        rect.anchoredPosition = new Vector2(
            normalizedPosition.x * canvasRect.rect.width,
            normalizedPosition.y * canvasRect.rect.height);

        MobileLayoutItem item =
            rect.gameObject.AddComponent<MobileLayoutItem>();
        item.owner = this;
        item.layoutId = layoutId;
    }

    private void EnsureEventSystem()
    {
        EventSystem eventSystem = FindAnyObjectByType<EventSystem>();

        if (eventSystem == null)
        {
            GameObject obj = new GameObject("EventSystem");
            eventSystem = obj.AddComponent<EventSystem>();
            obj.AddComponent<StandaloneInputModule>();
        }
        else if (eventSystem.GetComponent<StandaloneInputModule>() == null &&
                 eventSystem.GetComponent<BaseInputModule>() == null)
        {
            eventSystem.gameObject.AddComponent<StandaloneInputModule>();
        }
    }

    internal void HandleLookDrag(PointerEventData eventData)
    {
        if (!IsEditingLayout)
        {
            pendingLookDelta += eventData.delta;
            pendingLookFrame = Time.frameCount;
        }
    }

    public Vector2 ConsumeLookDelta()
    {
        Vector2 value = pendingLookDelta;
        pendingLookDelta = Vector2.zero;
        pendingLookFrame = -1;
        return value;
    }

    // WASD tuşlarına basıldığında ve bırakıldığında çağrılır.
    internal void HandleMoveDown(MoveDirection direction)
    {
        if (IsEditingLayout)
            return;

        int index = (int)direction;
        if (movementHeld[index])
            return;

        movementHeld[index] = true;
        SetDirectionActive(direction, true);
        RefreshMovementInput();
    }

    internal void HandleMoveUp(MoveDirection direction)
    {
        int index = (int)direction;
        movementHeld[index] = false;
        SetDirectionActive(direction, false);
        RefreshMovementInput();
    }

    private void RefreshMovementInput()
    {
        float x = (movementHeld[(int)MoveDirection.Right] ? 1f : 0f)
                - (movementHeld[(int)MoveDirection.Left] ? 1f : 0f);

        float y = (movementHeld[(int)MoveDirection.Forward] ? 1f : 0f)
                - (movementHeld[(int)MoveDirection.Backward] ? 1f : 0f);

        MovementInput = Vector2.ClampMagnitude(new Vector2(x, y), 1f);
    }

    internal void HandleJoystick(PointerEventData eventData)
    {
        if (IsEditingLayout || joystickBase == null)
            return;

        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(
            joystickBase, eventData.position, eventData.pressEventCamera,
            out Vector2 localPoint))
            return;

        Vector2 input = Vector2.ClampMagnitude(localPoint / JoystickRadius, 1f);
        MovementInput = input;

        if (joystickKnob != null)
            joystickKnob.anchoredPosition = input * JoystickRadius;

        SetDirectionActive(MoveDirection.Forward, input.y > 0.66f);
        SetDirectionActive(MoveDirection.Backward, input.y < -0.66f);
        SetDirectionActive(MoveDirection.Left, input.x < -0.66f);
        SetDirectionActive(MoveDirection.Right, input.x > 0.66f);
    }

    internal void ReleaseJoystick()
    {
        MovementInput = Vector2.zero;

        if (joystickKnob != null)
            joystickKnob.anchoredPosition = Vector2.zero;

        SetDirectionActive(MoveDirection.Forward, false);
        SetDirectionActive(MoveDirection.Backward, false);
        SetDirectionActive(MoveDirection.Left, false);
        SetDirectionActive(MoveDirection.Right, false);
    }

    private void SetDirectionActive(MoveDirection direction, bool active)
    {
        int index = (int)direction;

        if (active && !directionWasActive[index])
        {
            float now = Time.unscaledTime;

            if (now - lastDirectionTap[index] <= DoubleTapWindow)
                directionDoubleTap[index] = true;

            lastDirectionTap[index] = now;
        }

        directionWasActive[index] = active;
    }

    public bool ConsumeDoubleTap(MoveDirection direction)
    {
        int index = (int)direction;
        bool result = directionDoubleTap[index];
        directionDoubleTap[index] = false;
        return result;
    }

    internal void HandleActionDown(int actionValue)
    {
        if (IsEditingLayout)
            return;

        ActionButton action = (ActionButton)actionValue;

        switch (action)
        {
            case ActionButton.Jump:
                if (Time.unscaledTime - lastJumpTapTime <= DoubleTapWindow)
                    jumpDoubleTap = true;

                lastJumpTapTime = Time.unscaledTime;
                jumpPressed = true;
                jumpHeld = true;
                break;

            case ActionButton.Attack:
                attackPressed = true;
                break;

            case ActionButton.Reload:
                reloadPressed = true;
                break;

            case ActionButton.LeftHook:
                leftHookHeld = true;
                leftHookPressed = true;
                break;

            case ActionButton.RightHook:
                rightHookHeld = true;
                rightHookPressed = true;
                break;

            case ActionButton.Pause:
                if (pauseMenu == null)
                    pauseMenu = FindAnyObjectByType<TitanPauseMenu>();

                if (pauseMenu != null)
                    pauseMenu.OpenFromMobile();
                break;
        }
    }

    internal void HandleActionUp(int actionValue)
    {
        ActionButton action = (ActionButton)actionValue;

        switch (action)
        {
            case ActionButton.Jump:
                jumpHeld = false;
                break;

            case ActionButton.LeftHook:
                leftHookHeld = false;
                leftHookReleased = true;
                break;

            case ActionButton.RightHook:
                rightHookHeld = false;
                rightHookReleased = true;
                break;
        }
    }

    public bool ConsumeJumpPressed()
    {
        bool value = jumpPressed;
        jumpPressed = false;
        return value;
    }

    public bool ConsumeJumpDoubleTap()
    {
        bool value = jumpDoubleTap;
        jumpDoubleTap = false;
        return value;
    }

    public bool IsJumpHeld => jumpHeld;

    public bool ConsumeAttackPressed()
    {
        bool value = attackPressed;
        attackPressed = false;
        return value;
    }

    public bool ConsumeReloadPressed()
    {
        bool value = reloadPressed;
        reloadPressed = false;
        return value;
    }

    public bool IsLeftHookHeld => leftHookHeld;
    public bool IsRightHookHeld => rightHookHeld;

    public bool ConsumeLeftHookPressed()
    {
        bool value = leftHookPressed;
        leftHookPressed = false;
        return value;
    }

    public bool ConsumeRightHookPressed()
    {
        bool value = rightHookPressed;
        rightHookPressed = false;
        return value;
    }

    public bool ConsumeLeftHookReleased()
    {
        bool value = leftHookReleased;
        leftHookReleased = false;
        return value;
    }

    public bool ConsumeRightHookReleased()
    {
        bool value = rightHookReleased;
        rightHookReleased = false;
        return value;
    }

    public void BeginLayoutEditing()
    {
        IsEditingLayout = true;
        ReleaseJoystick();

        jumpPressed = false;
        jumpHeld = false;
        jumpDoubleTap = false;
        attackPressed = false;
        reloadPressed = false;
        leftHookHeld = false;
        rightHookHeld = false;
        leftHookPressed = false;
        rightHookPressed = false;
        leftHookReleased = false;
        rightHookReleased = false;

        Array.Clear(directionDoubleTap, 0, directionDoubleTap.Length);

        SetEditBarVisible(true);
        SetButtonsRaycast(true);
    }

    public void FinishLayoutEditing()
    {
        SaveLayout();
        IsEditingLayout = false;
        SetEditBarVisible(false);
        SetButtonsRaycast(true);

        if (pauseMenu == null)
            pauseMenu = FindAnyObjectByType<TitanPauseMenu>();

        if (pauseMenu != null)
            pauseMenu.OnMobileLayoutEditFinished();
    }

    public void ResetLayout()
    {
        if (canvas == null || canvasRect == null)
            return;

        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "joystick");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "MoveW");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "MoveA");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "MoveS");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "MoveD");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "Sol Kanca");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "Sağ Kanca");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "Kılıç");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "Zıpla");
        PlayerPrefs.DeleteKey(LayoutKeyPrefix + "Ayarlar");

        ApplyDefaultLayout();
        PlayerPrefs.Save();
    }

    private void SetEditBarVisible(bool visible)
    {
        if (editBar != null)
            editBar.SetActive(visible);
    }

    private void SetButtonsRaycast(bool enabledValue)
    {
        if (canvas == null)
            return;

        Transform look = canvas.transform.Find("Camera Swipe Area");

        if (look != null)
        {
            Image image = look.GetComponent<Image>();

            if (image != null)
                image.raycastTarget = !IsEditingLayout;
        }
    }

    public void SaveLayout()
    {
        if (canvas == null || canvasRect == null)
            return;

        foreach (MobileLayoutItem item in
                 canvas.GetComponentsInChildren<MobileLayoutItem>(true))
        {
            if (item == null ||
                !(item.transform is RectTransform rect))
                continue;

            Vector2 normalized = new Vector2(
                rect.anchoredPosition.x / Mathf.Max(canvasRect.rect.width, 1f),
                rect.anchoredPosition.y / Mathf.Max(canvasRect.rect.height, 1f));

            PlayerPrefs.SetString(
                LayoutKeyPrefix + item.layoutId,
                normalized.x.ToString(
                    "R", System.Globalization.CultureInfo.InvariantCulture)
                + ","
                + normalized.y.ToString(
                    "R", System.Globalization.CultureInfo.InvariantCulture));
        }

        PlayerPrefs.Save();
    }

    private void ApplyDefaultLayout()
    {
        SetDefault("joystick", new Vector2(-0.39f, -0.30f));

        SetDefault("Sol Kanca", new Vector2(-0.205f, -0.245f));
        SetDefault("Sağ Kanca", new Vector2(-0.205f, -0.435f));
        SetDefault("Kılıç", new Vector2(0.395f, -0.355f));
        SetDefault("Zıpla", new Vector2(0.385f, -0.145f));
        SetDefault("Ayarlar", new Vector2(-0.465f, 0.425f));
    }

    private void SetDefault(string id, Vector2 normalized)
    {
        if (canvas == null || canvasRect == null)
            return;

        foreach (MobileLayoutItem item in
                 canvas.GetComponentsInChildren<MobileLayoutItem>(true))
        {
            if (item == null || item.layoutId != id)
                continue;

            if (item.transform is RectTransform rect)
            {
                rect.anchoredPosition = new Vector2(
                    normalized.x * canvasRect.rect.width,
                    normalized.y * canvasRect.rect.height);
            }

            break;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}

