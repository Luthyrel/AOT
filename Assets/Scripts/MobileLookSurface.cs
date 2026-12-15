using UnityEngine;
using UnityEngine.EventSystems;

public sealed class MobileLookSurface : MonoBehaviour, IDragHandler
{
    public TitanMobileControls owner;
    public void OnDrag(PointerEventData eventData)
    {
        if (owner != null) owner.HandleLookDrag(eventData);
    }
}
