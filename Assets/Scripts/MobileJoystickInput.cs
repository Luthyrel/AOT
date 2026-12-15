using UnityEngine;
using UnityEngine.EventSystems;

public sealed class MobileJoystickInput : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler
{
    public TitanMobileControls owner;

    public void OnPointerDown(PointerEventData eventData)
    {
        if (owner != null) owner.HandleJoystick(eventData);
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (owner != null) owner.HandleJoystick(eventData);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (owner != null) owner.ReleaseJoystick();
    }
}
