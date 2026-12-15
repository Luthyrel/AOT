using UnityEngine;
using UnityEngine.EventSystems;

public sealed class MobileDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
    public TitanMobileControls owner;
    private RectTransform rect;
    private RectTransform canvasRect;
    private Canvas parentCanvas;

    private void Awake()
    {
        rect = transform as RectTransform;
        parentCanvas = GetComponentInParent<Canvas>();
        if (parentCanvas != null)
            canvasRect = parentCanvas.transform as RectTransform;
    }

    public void OnBeginDrag(PointerEventData eventData) { }

    public void OnDrag(PointerEventData eventData)
    {
        if (owner == null || !owner.IsEditingLayout || rect == null || canvasRect == null)
            return;
        rect.anchoredPosition += eventData.delta / Mathf.Max(parentCanvas.scaleFactor, 0.01f);
        ClampInsideCanvas();
    }

    public void OnEndDrag(PointerEventData eventData) { }

    private void ClampInsideCanvas()
    {
        Vector2 p = rect.anchoredPosition;
        Vector2 halfCanvas = canvasRect.rect.size * 0.5f;
        Vector2 halfItem = rect.rect.size * 0.5f;
        p.x = Mathf.Clamp(p.x, -halfCanvas.x + halfItem.x * 0.55f, halfCanvas.x - halfItem.x * 0.55f);
        p.y = Mathf.Clamp(p.y, -halfCanvas.y + halfItem.y * 0.55f, halfCanvas.y - halfItem.y * 0.55f);
        rect.anchoredPosition = p;
    }
}
