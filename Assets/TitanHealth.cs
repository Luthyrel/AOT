
using UnityEngine;
using UnityEngine.UI;

public class TitanHealth : MonoBehaviour
{
    [Header("Health")]
    public int maxHealth = 3;
    public Transform napePoint;

    [Header("Health Bar")]
    public float barHeight = 3.5f;
    public float barWidth = 1.5f;
    public Vector3 barOffset = new Vector3(0f, 0.5f, 0f);

    private int currentHealth;
    private Canvas healthCanvas;
    private Image healthFill;
    private Camera mainCamera;
    [Header("Damage Flash")]
    public float flashDuration = 0.4f;

    private Renderer[] titanRenderers;
    private Color[] originalColors;
    private float flashTimer;
    private bool isFlashing;

    void Awake()
    {
        currentHealth = maxHealth;
        mainCamera = Camera.main;
        titanRenderers = GetComponentsInChildren<Renderer>();
        originalColors = new Color[titanRenderers.Length];

        for (int i = 0; i < titanRenderers.Length; i++)
        {
            originalColors[i] = titanRenderers[i].material.color;
        }
        CreateHealthBar();
        UpdateHealthBar();
    }

    void LateUpdate()
    {
        if (healthCanvas == null)
            return;

        if (mainCamera == null)
            mainCamera = Camera.main;

        healthCanvas.transform.position =
            transform.position + Vector3.up * barHeight + barOffset;
        healthCanvas.transform.localScale = Vector3.one * 0.01f;

        if (mainCamera != null)
        {
            healthCanvas.transform.rotation =
                mainCamera.transform.rotation;
        }
    }

    void CreateHealthBar()
    {
        GameObject canvasObject = new GameObject("Titan Health Bar");

        canvasObject.transform.SetParent(transform);
        canvasObject.transform.localPosition = Vector3.zero;

        healthCanvas = canvasObject.AddComponent<Canvas>();
        healthCanvas.renderMode = RenderMode.WorldSpace;
        healthCanvas.sortingOrder = 10;

        CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
        scaler.dynamicPixelsPerUnit = 10f;

        canvasObject.AddComponent<GraphicRaycaster>();

        RectTransform canvasRect =
            canvasObject.GetComponent<RectTransform>();

        canvasRect.sizeDelta = new Vector2(150f, 20f);
        canvasRect.localScale = Vector3.one;

        GameObject backgroundObject = new GameObject("Background");
        backgroundObject.transform.SetParent(canvasObject.transform, false);

        Image background = backgroundObject.AddComponent<Image>();
        background.color = Color.black;

        RectTransform backgroundRect =
            background.GetComponent<RectTransform>();

        backgroundRect.anchorMin = Vector2.zero;
        backgroundRect.anchorMax = Vector2.one;
        backgroundRect.offsetMin = Vector2.zero;
        backgroundRect.offsetMax = Vector2.zero;

        GameObject fillObject = new GameObject("Health Fill");
        fillObject.transform.SetParent(backgroundObject.transform, false);

        healthFill = fillObject.AddComponent<Image>();
        healthFill.color = Color.red;
        healthFill.type = Image.Type.Filled;
        healthFill.fillMethod = Image.FillMethod.Horizontal;
        healthFill.fillOrigin = (int)Image.OriginHorizontal.Left;
        healthFill.fillAmount = 1f;

        RectTransform fillRect =
            fillObject.GetComponent<RectTransform>();

        fillRect.anchorMin = Vector2.zero;
        fillRect.anchorMax = Vector2.one;
        fillRect.offsetMin = new Vector2(0.02f, 0.02f);
        fillRect.offsetMax = new Vector2(-0.02f, -0.02f);
    }

    public void TakeDamage(int damage)
    {
        if (currentHealth <= 0 || damage <= 0)
            return;

        currentHealth = Mathf.Max(0, currentHealth - damage);
        FlashRed();

        Debug.Log("Titan canı: " + currentHealth);

        UpdateHealthBar();

        if (currentHealth <= 0)
        {
            Debug.Log("Titan öldürüldü!");

            // Titan yok edilmeden önce ona bağlı kancaları bırak.
            TitanODMController[] controllers =
                FindObjectsByType<TitanODMController>();

            foreach (TitanODMController odm in controllers)
            {
                if (odm != null)
                    odm.ReleaseHooksOnTarget(transform);
            }

            Destroy(gameObject);
        }
    }

    void Update()
    {
        if (!isFlashing)
            return;

        flashTimer -= Time.deltaTime;

        if (flashTimer <= 0f)
        {
            for (int i = 0; i < titanRenderers.Length; i++)
            {
                if (titanRenderers[i] != null)
                    titanRenderers[i].material.color = originalColors[i];
            }

            isFlashing = false;
        }
    }
    
    void FlashRed()
    {
        isFlashing = true;
        flashTimer = flashDuration;

        for (int i = 0; i < titanRenderers.Length; i++)
        {
            if (titanRenderers[i] != null)
                titanRenderers[i].material.color = Color.red;
        }
    }

    void UpdateHealthBar()
    {
        if (healthFill == null)
            return;

        float healthPercent = maxHealth > 0
            ? (float)currentHealth / maxHealth
            : 0f;

        RectTransform fillRect = healthFill.rectTransform;
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.pivot = new Vector2(0f, 0.5f);
        fillRect.offsetMin = new Vector2(0.02f, 0.02f);
        fillRect.offsetMax = new Vector2(0f, -0.02f);

        RectTransform backgroundRect =
            healthFill.transform.parent.GetComponent<RectTransform>();

        float inset = 0.04f;
        fillRect.sizeDelta = new Vector2(
            Mathf.Max(0f, (backgroundRect.rect.width - inset) * healthPercent),
            -0.04f
        );

        if (currentHealth >= 3)
            healthFill.color = Color.green;
        else if (currentHealth == 2)
            healthFill.color = Color.yellow;
        else
            healthFill.color = Color.red;
    }
}
