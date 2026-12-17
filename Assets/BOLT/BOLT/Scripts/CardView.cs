using UnityEngine;
using UnityEngine.EventSystems;

// Clic = agrandir ou cibler, glisser-déposer = jouer
public class CardView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
{
    public System.Action click;
    public System.Action<Vector2> drop; // seulement pour les cartes en main

    public void OnBeginDrag(PointerEventData e)
    {
        if (drop != null) transform.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData e)
    {
        if (drop != null) transform.position = e.position;
    }

    public void OnEndDrag(PointerEventData e) => drop?.Invoke(e.position);

    public void OnPointerClick(PointerEventData e)
    {
        if (!e.dragging) click?.Invoke();
    }
}
