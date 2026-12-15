using UnityEngine;
using UnityEngine.EventSystems;

public sealed class MobileActionButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    public TitanMobileControls owner;
    public TitanMobileControls.ActionButton action;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (owner != null) owner.HandleActionDown((int)action);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (owner != null) owner.HandleActionUp((int)action);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (owner != null) owner.HandleActionUp((int)action);
    }
}
