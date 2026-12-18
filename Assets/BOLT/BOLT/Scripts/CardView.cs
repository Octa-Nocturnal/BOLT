using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Clic = ouvrir le menu ou cibler, glisser-déposer = jouer.
// Dans le menu défilant : glisser fait défiler, appui long = sortir la carte pour la glisser sur le terrain.
// Feedback : la carte s'enfonce légèrement quand on la touche, grossit quand on la soulève
// et s'incline dans le sens du mouvement pendant qu'on la glisse.
public class CardView : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler,
                        IPointerClickHandler, IPointerDownHandler, IPointerUpHandler
{
    const float HoldSeconds = 0.45f, PressScale = 1.06f, DragScale = 1.18f, MaxTilt = 16f;

    public System.Action click;
    public System.Action<Vector2> drop;           // carte glissable (main, ou carte sortie du menu)
    public System.Action<CardView, Vector2> move; // pendant le glisser (position à l'écran)
    public ScrollRect scroll;                     // dans le menu défilant : les glissements le font défiler
    public System.Action<CardView> lift;          // dans le menu défilant : appui long (une seule fois)
    public System.Action idle;                    // carte sortie du menu puis relâchée sans glisser

    Vector2 last, previous;
    PointerEventData press;
    float pressTime, baseAngle, tilt;
    bool held, dragged, dragging;

    // Sur mobile, la carte reste au-dessus du doigt pour qu'on la voie
    static Vector2 Lifted => Application.isMobilePlatform ? new Vector2(0, 140) : Vector2.zero;

    bool Draggable => drop != null && scroll == null;

    void Update()
    {
        if (dragging) FollowFinger();
        if (press == null || lift == null || press.dragging || Time.unscaledTime - pressTime < HoldSeconds) return;
        PointerEventData p = press;
        press = null;
        lift(this);
        held = true;
        StartDrag(p.position);
        transform.position = last;
    }

    void StartDrag(Vector2 position)
    {
        last = previous = position + Lifted;
        baseAngle = transform.localEulerAngles.z;
        tilt = 0;
        dragging = true;
    }

    // La carte grossit et penche selon la vitesse horizontale du doigt
    void FollowFinger()
    {
        float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
        float speed = (last.x - previous.x) / dt;
        previous = last;
        tilt = Mathf.Lerp(tilt, Mathf.Clamp(-speed * 0.012f, -MaxTilt, MaxTilt), 1 - Mathf.Exp(-14f * dt));
        transform.localEulerAngles = new Vector3(0, 0, baseAngle + tilt);
        transform.localScale = Vector3.Lerp(transform.localScale, Vector3.one * DragScale, 1 - Mathf.Exp(-18f * dt));
    }

    public void OnPointerDown(PointerEventData e)
    {
        press = e;
        pressTime = Time.unscaledTime;
        held = dragged = false;
        if (Draggable) transform.localScale = Vector3.one * PressScale;
    }

    public void OnPointerUp(PointerEventData e)
    {
        press = null;
        if (!dragged && !held) transform.localScale = Vector3.one;
        if (held && !dragged) idle?.Invoke();
    }

    public void OnBeginDrag(PointerEventData e)
    {
        dragged = true;
        press = null;
        if (scroll != null) { scroll.OnBeginDrag(e); return; }
        if (drop == null) return;
        StartDrag(e.position);
        transform.SetAsLastSibling();
    }

    public void OnDrag(PointerEventData e)
    {
        if (scroll != null) { scroll.OnDrag(e); return; }
        if (drop == null) return;
        last = e.position + Lifted;
        transform.position = last;
        move?.Invoke(this, last);
    }

    public void OnEndDrag(PointerEventData e)
    {
        if (scroll != null) { scroll.OnEndDrag(e); return; }
        dragging = false;
        drop?.Invoke(last);
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (!e.dragging && !held) click?.Invoke();
    }
}
