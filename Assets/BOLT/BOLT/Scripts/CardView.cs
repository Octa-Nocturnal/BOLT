using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Clic = ouvrir le menu ou cibler, glisser-déposer = jouer.
// Dans le menu défilant : glisser fait défiler, appui long = sortir la carte pour la glisser sur le terrain.
public class CardView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
                        IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
{
    const float HoldSeconds = 0.45f;

    public System.Action click;
    public System.Action<Vector2> drop;   // carte glissable (main, ou carte sortie du menu)
    public ScrollRect scroll;             // dans le menu défilant : les glissements le font défiler
    public System.Action<CardView> lift;  // dans le menu défilant : appui long (une seule fois)
    public System.Action idle;            // carte sortie du menu puis relâchée sans glisser

    Vector2 last;
    PointerEventData press;
    float pressTime;
    bool held, dragged;

    // Sur mobile, la carte reste au-dessus du doigt pour qu'on la voie
    static Vector2 Lifted => Application.isMobilePlatform ? new Vector2(0, 140) : Vector2.zero;

    void Update()
    {
        if (press == null || lift == null || press.dragging || Time.unscaledTime - pressTime < HoldSeconds) return;
        PointerEventData p = press;
        press = null;
        lift(this);
        held = true;
        last = p.position + Lifted;
        transform.position = last;
    }

    public void OnPointerDown(PointerEventData e)
    {
        press = e;
        pressTime = Time.unscaledTime;
        held = dragged = false;
    }

    public void OnPointerUp(PointerEventData e)
    {
        press = null;
        if (held && !dragged) idle?.Invoke();
    }

    public void OnBeginDrag(PointerEventData e)
    {
        dragged = true;
        press = null;
        if (scroll != null) { scroll.OnBeginDrag(e); return; }
        last = e.position + Lifted;
        if (drop != null) transform.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData e)
    {
        if (scroll != null) { scroll.OnDrag(e); return; }
        if (drop == null) return;
        last = e.position + Lifted;
        transform.position = last;
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (scroll != null) { scroll.OnEndDrag(e); return; }
        drop?.Invoke(last);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (!e.dragging && !held) click?.Invoke();
    }
}
