using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Menus + interface de jeu. Démarre tout seul quand on appuie sur Play.
// Les positions sont en pixels, mesurées sur tes maquettes (origine en haut à gauche).
public class BoltApp : MonoBehaviour
{
    BoltRules rules;
    CanvasScaler scaler;
    RectTransform stage;
    Font font;
    Texture2D dot;
    float offset; // bord gris rogné sur la maquette du plateau
    bool busy;
    Card kit, first;
    string message = "";
    readonly Dictionary<RectTransform, Card> targets = new Dictionary<RectTransform, Card>();
    static readonly Color Or = new Color(0.82f, 0.62f, 0.22f);
    static readonly Color Fond = new Color(0.1f, 0.1f, 0.1f, 0.92f);

    [RuntimeInitializeOnLoadMethod]
    static void Boot() { new GameObject("BOLT").AddComponent<BoltApp>(); }

    void Start()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        stage = new GameObject("Stage", typeof(RectTransform)).GetComponent<RectTransform>();
        stage.SetParent(go.transform, false);

        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().AssignDefaultActions();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }

        // Pastille ronde pour les PA dépensés
        dot = new Texture2D(64, 64);
        for (int x = 0; x < 64; x++)
            for (int y = 0; y < 64; y++)
                dot.SetPixel(x, y, Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) < 31 ? Color.white : Color.clear);
        dot.Apply();

        MainMenu();
    }

    // ---------- Menus ----------

    void Screen_(string background, float width, float height)
    {
        StopAllCoroutines();
        busy = false;
        offset = 0;
        scaler.referenceResolution = stage.sizeDelta = new Vector2(width, height);
        Clear();
        Picture(background, width / 2, height / 2, width, height);
    }

    void MainMenu()
    {
        Screen_("menu", 1219, 737);
        Hotspot(616, 454, 290, 125, ModeMenu);
        Hotspot(615, 581, 222, 86, StartGame); // tutoriel : partie normale pour l'instant
        Hotspot(1110, 110, 80, 80, Settings);
    }

    void ModeMenu()
    {
        Screen_("modes", 1219, 737);
        // Sans IA ni réseau, les trois modes lancent la même partie
        for (int i = 0; i < 3; i++) Hotspot(608, 307 + i * 108, 342, 86, StartGame);
        Hotspot(100, 90, 80, 80, MainMenu, "<", Or);
    }

    void Settings()
    {
        Box(609, 368, 1219, 737, Fond);
        Hotspot(609, 320, 360, 90, () => Application.Quit(), "Quitter le jeu", Or);
        Hotspot(609, 440, 360, 90, MainMenu, "Retour", Or);
    }

    // ---------- Partie ----------

    void StartGame()
    {
        Screen_("board", 1638, 920);
        rules = new BoltRules();
        kit = first = null;
        message = "Glisse une carte sur le terrain. Touche la benne pour piocher.";
        Refresh();
        StartCoroutine(Intro());
    }

    IEnumerator Intro()
    {
        busy = true;
        yield return Banner("Tour du joueur");
        busy = false;
    }

    void Refresh()
    {
        Clear();
        offset = 0;
        Picture("board", 819, 460, 1638, 920);
        offset = 18;

        // PA du joueur et de l'adversaire (factice : toujours pleins)
        for (int i = 0; i < 4 - rules.ap; i++)
            Raw(dot, 1368 + i * 78, 874, 56, 56, new Color(0.15f, 0.1f, 0.05f, 0.85f));

        Text_(rules.foe.hp.ToString(), 1534, 75, 160, 90, 70, Color.white);
        Text_(rules.me.hp.ToString(), 143, 812, 160, 90, 70, Color.white);

        Row(rules.foe.weapons, 535, 267, 142.8f);
        Row(rules.me.weapons, 535, 712, 142.8f);
        Row(rules.foe.shields, 890, 424, 143);
        Row(rules.me.shields, 608, 556, 143);

        float step = Mathf.Min(150, 800f / Mathf.Max(1, rules.hand.Count));
        for (int i = 0; i < rules.hand.Count; i++)
        {
            Card c = rules.hand[i];
            var view = View(c, 833 + (i - (rules.hand.Count - 1) / 2f) * step, 862, 145);
            view.click = () => Zoom(c);
            view.drop = p => Drop(c, p);
        }

        Hotspot(1413, 488, 220, 180, () => { if (!busy && rules.Draw()) AfterAction(); else Say("Impossible de piocher"); });
        Text_("Pioche : " + rules.deck.Count, 1413, 610, 220, 40, 24, Color.white);
        Hotspot(1545, 660, 90, 90, () => { if (!busy) StartCoroutine(EndTurn()); }, "✓", Or);
        Hotspot(120, 330, 130, 70, () => { if (!busy) StartCoroutine(Forfeit()); }, "Quitter", Or);
        Text_(message, 833, 180, 1100, 40, 24, Color.white);
    }

    void Row(List<Card> cards, float x, float y, float step)
    {
        for (int i = 0; i < cards.Count; i++)
        {
            Card c = cards[i];
            var view = View(c, x + i * step, y, 128);
            view.click = () => Touch(c);
            targets[(RectTransform)view.transform] = c;
        }
    }

    CardView View(Card c, float x, float y, float size)
    {
        var image = Picture(c.image, x, y, size, size);
        image.raycastTarget = true;
        // La carte tourne pour montrer les utilisations restantes
        if (c.uses > 0) image.rectTransform.localEulerAngles = new Vector3(0, 0, 90 * (BoltRules.Durability - c.uses));
        return image.gameObject.AddComponent<CardView>();
    }

    void Zoom(Card c)
    {
        if (busy) return;
        var shade = Box(819 + offset, 460 + offset, 1638, 920, Fond);
        var button = shade.gameObject.AddComponent<Button>();
        button.onClick.AddListener(() => Refresh());
        var big = View(c, 833, 470, 650);
        big.click = () => Refresh();
    }

    void Drop(Card c, Vector2 screen)
    {
        if (busy) { Refresh(); return; }

        Card target = null;
        foreach (var pair in targets)
            if (RectTransformUtility.RectangleContainsScreenPoint(pair.Key, screen, null)) target = pair.Value;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, screen, null, out Vector2 local);
        bool onBoard = stage.sizeDelta.y / 2 - local.y < 760; // au-dessus de la main

        string refusal = rules.Refusal(c);
        if (!onBoard) Refresh();
        else if (refusal != null) Say(refusal);
        else if (c.kind == Kind.Laser)
        {
            if (target == null) { Say("Lâche le laser sur une arme ou un bouclier"); return; }
            rules.Laser(c, target);
            AfterAction();
        }
        else if (c.kind == Kind.Kit)
        {
            kit = c;
            first = target;
            Say(first == null ? "Touche les 2 équipements à échanger" : "Touche le 2e équipement");
        }
        else
        {
            rules.Equip(c);
            AfterAction();
        }
    }

    void Touch(Card c)
    {
        if (busy) return;
        if (kit == null) { Zoom(c); return; }
        if (first == null) { first = c; Say("Touche le 2e équipement"); return; }
        bool done = rules.Swap(kit, first, c);
        kit = first = null;
        if (done) AfterAction();
        else Say("Échange impossible");
    }

    void Say(string text) { message = text; Refresh(); }

    void AfterAction()
    {
        kit = first = null;
        message = "";
        Refresh();
        if (rules.ap == 0) StartCoroutine(EndTurn());
    }

    IEnumerator EndTurn()
    {
        busy = true;
        kit = first = null;
        yield return new WaitForSeconds(0.5f);
        yield return Banner("Fin du tour");

        Card[] program = rules.me.weapons.ToArray();
        for (int i = 0; i < program.Length && rules.foe.hp > 0; i++)
        {
            message = "Arme " + (i + 1) + " : " + rules.Attack(program, i);
            Refresh();
            yield return new WaitForSeconds(1.2f);
        }

        if (rules.foe.hp == 0)
        {
            yield return Banner("Victoire !");
            MainMenu();
            yield break;
        }

        rules.DrawFree();
        message = "";
        Refresh();
        yield return Banner("Tour adverse (il passe)");
        rules.ap = BoltRules.TurnAP;
        Refresh();
        yield return Banner("Tour du joueur");
        busy = false;
    }

    IEnumerator Forfeit()
    {
        busy = true;
        yield return Banner("Victoire de l'adversaire");
        MainMenu();
    }

    IEnumerator Banner(string text)
    {
        var band = Box(819 + offset, 460 + offset, 1638, 140, Fond);
        var label = Text_(text, 819 + offset, 460 + offset, 1600, 130, 60, Or);
        yield return new WaitForSeconds(1.1f);
        Destroy(band.gameObject);
        Destroy(label.gameObject);
    }

    // ---------- Outils d'affichage ----------

    void Clear()
    {
        targets.Clear();
        foreach (Transform child in stage)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    T Node<T>(float x, float y, float width, float height) where T : Component
    {
        var go = new GameObject("UI", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(stage, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x - offset, offset - y);
        rect.sizeDelta = new Vector2(width, height);
        return go.AddComponent<T>();
    }

    RawImage Raw(Texture texture, float x, float y, float w, float h, Color color)
    {
        var image = Node<RawImage>(x, y, w, h);
        image.texture = texture;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    RawImage Picture(string name, float x, float y, float w, float h) =>
        Raw(Resources.Load<Texture2D>("BOLT/" + name), x, y, w, h, Color.white);

    Image Box(float x, float y, float w, float h, Color color)
    {
        var image = Node<Image>(x, y, w, h);
        image.color = color;
        return image;
    }

    Text Text_(string content, float x, float y, float w, float h, int size, Color color)
    {
        var text = Node<Text>(x, y, w, h);
        text.font = font;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        text.text = content;
        text.gameObject.AddComponent<Outline>().effectDistance = new Vector2(2, -2);
        return text;
    }

    void Hotspot(float x, float y, float w, float h, System.Action action, string label = null, Color color = default)
    {
        var image = Box(x, y, w, h, color); // sans couleur = zone invisible sur la maquette
        image.gameObject.AddComponent<Button>().onClick.AddListener(() => action());
        if (label != null) Text_(label, x, y, w, h, 34, Color.white);
    }
}
