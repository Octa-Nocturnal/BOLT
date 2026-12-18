using UnityEngine;
using UnityEngine.EventSystems;

// Clic = ouvrir le menu des cartes ou cibler, glisser-déposer = jouer
public class CardView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
{
    public System.Action click;
    public System.Action<Vector2> drop; // seulement pour les cartes en main
    Vector2 last;

    public void OnBeginDrag(PointerEventData e)
    {
        last = e.position;
        if (drop != null) transform.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData e)
    {
        if (drop == null) return;
        // Sur mobile, la carte reste au-dessus du doigt pour qu'on la voie
        last = e.position + (Application.isMobilePlatform ? new Vector2(0, 140) : Vector2.zero);
        transform.position = last;
    }

    public void OnEndDrag(PointerEventData e) => drop?.Invoke(last);

    public void OnPointerClick(PointerEventData e)
    {
        if (!e.dragging) click?.Invoke();
    }
}
