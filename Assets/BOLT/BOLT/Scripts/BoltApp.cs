using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Menus + interface de jeu. Démarre tout seul quand on appuie sur Play.
// Les positions sont en pixels, mesurées sur tes maquettes (origine en haut à gauche).
public class BoltApp : MonoBehaviour
{
    // Boutons "Quitter" (haut gauche) et "Fin de tour" (bas droite) : collés aux bords, juste à côté
    // des barres de PA, en miroir l'un de l'autre. Réglages en pixels, à modifier ici.
    const float BoutonL = 230, BoutonH = 70, MargeBord = 6, HauteurBarrePA = 105, EcartBarrePA = 12, HautBarrePAJoueur = 800;

    BoltRules rules;
    CanvasScaler scaler;
    RectTransform stage, layer; // stage = décor qu'on redessine, layer = bandeaux et menu défilant
    Font font;
    Texture2D dot;
    float offset; // bord gris rogné sur la maquette du plateau
    bool busy;
    Card kit, first;
    string message = "";
    readonly Dictionary<Card, GameObject> handViews = new Dictionary<Card, GameObject>();
    readonly Dictionary<RectTransform, Card> targets = new Dictionary<RectTransform, Card>();
    static readonly Color Or = new Color(0.82f, 0.62f, 0.22f);
    static readonly Color Fond = new Color(0.1f, 0.1f, 0.1f, 0.92f);

    float W => stage.sizeDelta.x;
    float H => stage.sizeDelta.y;

    [RuntimeInitializeOnLoadMethod]
    static void Boot() { new GameObject("BOLT").AddComponent<BoltApp>(); }

    void Start()
    {
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Screen.orientation = ScreenOrientation.LandscapeLeft;

        // Fond uni derrière l'interface (sinon on voit le ciel d'Unity sur les côtés)
        Camera cam = Camera.main;
        if (cam == null) cam = new GameObject("Camera", typeof(Camera)).GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.07f, 0.06f, 0.05f);

        var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        stage = new GameObject("Stage", typeof(RectTransform)).GetComponent<RectTransform>();
        stage.SetParent(go.transform, false);
        layer = new GameObject("Layer", typeof(RectTransform)).GetComponent<RectTransform>();
        layer.SetParent(go.transform, false);

        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem));
#if ENABLE_INPUT_SYSTEM
            es.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>().AssignDefaultActions();
#else
            es.AddComponent<StandaloneInputModule>();
#endif
        }
        // Seuil de glissement adapté aux écrans tactiles (évite qu'un tap devienne un glisser)
        EventSystem.current.pixelDragThreshold = Mathf.Clamp((int)(Screen.dpi / 12f), 10, 40);

        // Pastille ronde pour les PA dépensés
        dot = new Texture2D(64, 64);
        for (int x = 0; x < 64; x++)
            for (int y = 0; y < 64; y++)
                dot.SetPixel(x, y, Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f)) < 31 ? Color.white : Color.clear);
        dot.Apply();

        MainMenu();
    }

    // ---------- Menus ----------

    // cover = l'image remplit tout l'écran (quitte à rogner un peu), sinon elle tient en entier
    void Screen_(string background, float width, float height, bool cover)
    {
        StopAllCoroutines();
        busy = false;
        offset = 0;
        kit = first = null;
        scaler.referenceResolution = stage.sizeDelta = layer.sizeDelta = new Vector2(width, height);
        scaler.screenMatchMode = cover ? CanvasScaler.ScreenMatchMode.Shrink : CanvasScaler.ScreenMatchMode.Expand;
        ClearLayer();
        Clear();
        Picture(background, width / 2, height / 2, width, height);
    }

    void MainMenu()
    {
        Screen_("menu", 1219, 737, true);
        Hotspot(616, 454, 290, 125, ModeMenu);
        Hotspot(615, 581, 222, 86, () => StartGame(true)); // tutoriel : l'adversaire a déjà des cartes
        Hotspot(1110, 110, 80, 80, Settings);
    }

    void ModeMenu()
    {
        Screen_("modes", 1219, 737, true);
        // Sans IA ni réseau, les trois modes lancent la même partie vierge
        for (int i = 0; i < 3; i++) Hotspot(608, 307 + i * 108, 342, 86, () => StartGame(false));
        Hotspot(110, 130, 90, 90, MainMenu, "<", Or);
    }

    void Settings()
    {
        Box(609, 368, 1219, 737, Fond);
        Hotspot(609, 320, 360, 90, () => Application.Quit(), "Quitter le jeu", Or);
        Hotspot(609, 440, 360, 90, MainMenu, "Retour", Or);
    }

    // ---------- Partie ----------

    void StartGame(bool tutorial)
    {
        Screen_("board", 1638, 920, false);
        rules = new BoltRules(tutorial);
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

        // PA du joueur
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
            view.click = () => Browse(rules.hand, c, "Main");
            view.drop = p => Drop(c, p);
            handViews[c] = view.gameObject;
        }

        // Pioche
        Hotspot(1413, 488, 200, 160, () =>
        {
            if (busy) return;
            if (rules.Draw()) AfterAction();
            else Say(rules.deck.Count == 0 ? "La pioche est vide" : "Plus de PA pour piocher");
        });
        Text_("Pioche : " + rules.deck.Count, 1413, 585, 200, 36, 22, Color.white);

        // Défausse : la dernière carte reste visible sur l'incinérateur
        if (rules.discard.Count > 0)
            Picture(rules.discard[rules.discard.Count - 1].image, 306, 478, 90, 90);
        Hotspot(306, 485, 150, 140, () =>
        {
            if (busy) return;
            if (rules.discard.Count == 0) Say("La défausse est vide");
            else Browse(rules.discard, rules.discard[rules.discard.Count - 1], "Défausse");
        });
        Text_("Défausse : " + rules.discard.Count, 306, 565, 200, 36, 22, Color.white);

        float bx = MargeBord + BoutonL / 2, by = HauteurBarrePA + EcartBarrePA + BoutonH / 2;
        Hotspot(offset + W - bx, offset + HautBarrePAJoueur - EcartBarrePA - BoutonH / 2, BoutonL, BoutonH, () => { if (!busy) StartCoroutine(EndTurn()); }, "Fin de tour", Or);
        Hotspot(offset + bx, offset + by, BoutonL, BoutonH, () => { if (!busy) StartCoroutine(Forfeit()); }, "Quitter", Or);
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
        Rotate(image, c);
        return image.gameObject.AddComponent<CardView>();
    }

    // La carte tourne pour montrer les utilisations restantes
    void Rotate(RawImage image, Card c)
    {
        if (c.uses > 0) image.rectTransform.localEulerAngles = new Vector3(0, 0, 90 * (BoltRules.Durability - c.uses));
    }

    List<Card> BoardCards()
    {
        var all = new List<Card>(rules.foe.weapons);
        all.AddRange(rules.foe.shields);
        all.AddRange(rules.me.weapons);
        all.AddRange(rules.me.shields);
        return all;
    }

    // Menu défilant : toutes les cartes de la liste, on commence sur la carte touchée
    void Browse(List<Card> cards, Card current, string title)
    {
        if (busy || cards.Count == 0) return;
        ClearLayer();
        const float slot = 600, size = 560, height = 640;
        float pad = (W - slot) / 2;

        // Toucher en dehors des cartes ferme le menu
        Box(W / 2, H / 2, W, H, Fond, layer).gameObject.AddComponent<Button>().onClick.AddListener(ClearLayer);
        Text_(title + " (" + cards.Count + ")", W / 2, 70, 900, 70, 44, Or, layer);
        Text_("Fais glisser pour parcourir", W / 2, H - 60, 1200, 50, 26, Color.white, layer);
        Hotspot(W - 130, 70, 200, 70, ClearLayer, "Fermer", Or, layer);

        var view = Box(W / 2, H / 2, W, height, Color.clear, layer);
        view.gameObject.AddComponent<RectMask2D>();
        var content = new GameObject("Contenu", typeof(RectTransform)).GetComponent<RectTransform>();
        content.SetParent(view.transform, false);
        content.anchorMin = content.anchorMax = new Vector2(0, 0.5f);
        content.pivot = new Vector2(0, 0.5f);
        content.sizeDelta = new Vector2(cards.Count * slot + 2 * pad, height);
        content.anchoredPosition = new Vector2(-Mathf.Max(0, cards.IndexOf(current)) * slot, 0);

        var scroll = view.gameObject.AddComponent<ScrollRect>();
        scroll.content = content;
        scroll.horizontal = true;
        scroll.vertical = false;
        scroll.movementType = ScrollRect.MovementType.Elastic;

        // Appui long possible seulement sur les cartes de la main (les seules qu'on peut jouer)
        bool inHand = ReferenceEquals(cards, rules.hand);
        for (int i = 0; i < cards.Count; i++)
        {
            var image = new GameObject("Carte", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
            var rect = image.rectTransform;
            rect.SetParent(content, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0, 0.5f);
            rect.sizeDelta = new Vector2(size, size);
            rect.anchoredPosition = new Vector2(pad + i * slot + slot / 2, 0);
            image.texture = Resources.Load<Texture2D>("BOLT/" + cards[i].image);
            Rotate(image, cards[i]);

            var cardView = image.gameObject.AddComponent<CardView>();
            cardView.scroll = scroll;
            if (inHand)
            {
                Card card = cards[i];
                cardView.lift = v => Lift(v, card);
            }
        }

    }

    // Appui long sur une carte du menu : le menu se ferme, la carte suit le doigt comme si on la glissait de la main
    void Lift(CardView view, Card c)
    {
        var rect = (RectTransform)view.transform;
        rect.SetParent(layer, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(145, 145);
        rect.SetAsLastSibling();
        foreach (Transform child in layer)
            if (child != rect)
            {
                child.gameObject.SetActive(false);
                Destroy(child.gameObject);
            }
        if (handViews.TryGetValue(c, out GameObject original) && original) original.SetActive(false);

        view.scroll = null;
        view.lift = null;
        view.drop = p => { ClearLayer(); Drop(c, p); };
        view.idle = () => { ClearLayer(); Refresh(); };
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
        if (kit == null) { Browse(BoardCards(), c, "Terrain"); return; }
        if (first == null) { first = c; Say("Touche le 2e équipement"); return; }
        bool done = rules.Swap(kit, first, c);
        kit = first = null;
        if (done) AfterAction();
        else Say("Échange impossible");
    }

    string ReshuffleNote()
    {
        if (!rules.reshuffled) return "";
        rules.reshuffled = false;
        return "La défausse a été remélangée dans la pioche";
    }

    void Say(string text) { message = text; Refresh(); }

    void AfterAction()
    {
        kit = first = null;
        message = ReshuffleNote();
        Refresh();
        // Fin de tour automatique : plus de PA, ou plus rien à faire (pioche vide, main injouable)
        if (rules.ap == 0 || !rules.CanAct()) StartCoroutine(EndTurn());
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
            message = "Arme " + (i + 1) + " : " + rules.Attack(rules.me, rules.foe, program, i);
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
        message = ReshuffleNote();
        Refresh();
        yield return Banner(rules.foe.weapons.Count > 0 ? "Tour adverse" : "Tour adverse (il passe)");

        // Pas d'IA : le bot lance seulement le programme d'attaque qu'il a déjà
        Card[] botProgram = rules.foe.weapons.ToArray();
        for (int i = 0; i < botProgram.Length && rules.me.hp > 0; i++)
        {
            message = "Adversaire, arme " + (i + 1) + " : " + rules.Attack(rules.foe, rules.me, botProgram, i);
            Refresh();
            yield return new WaitForSeconds(1.2f);
        }

        if (rules.me.hp == 0)
        {
            yield return Banner("Défaite...");
            MainMenu();
            yield break;
        }

        message = "";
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

    // Le bandeau vit dans "layer" : redessiner le plateau ne peut plus le détruire en cours de route
    IEnumerator Banner(string text)
    {
        var band = Box(W / 2, H / 2, W, 140, Fond, layer);
        var label = Text_(text, W / 2, H / 2, W - 100, 130, 60, Or, layer);
        yield return new WaitForSeconds(1.1f);
        if (band) Destroy(band.gameObject);
        if (label) Destroy(label.gameObject);
    }

    // ---------- Outils d'affichage ----------

    void Clear()
    {
        targets.Clear();
        handViews.Clear();
        foreach (Transform child in stage)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    void ClearLayer()
    {
        foreach (Transform child in layer)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    T Node<T>(float x, float y, float width, float height, RectTransform parent = null) where T : Component
    {
        RectTransform host = parent != null ? parent : stage;
        float o = host == stage ? offset : 0;
        var go = new GameObject("UI", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(host, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x - o, o - y);
        rect.sizeDelta = new Vector2(width, height);
        return go.AddComponent<T>();
    }

    RawImage Raw(Texture texture, float x, float y, float w, float h, Color color, RectTransform parent = null)
    {
        var image = Node<RawImage>(x, y, w, h, parent);
        image.texture = texture;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    RawImage Picture(string name, float x, float y, float w, float h) =>
        Raw(Resources.Load<Texture2D>("BOLT/" + name), x, y, w, h, Color.white);

    Image Box(float x, float y, float w, float h, Color color, RectTransform parent = null)
    {
        var image = Node<Image>(x, y, w, h, parent);
        image.color = color;
        return image;
    }

    Text Text_(string content, float x, float y, float w, float h, int size, Color color, RectTransform parent = null)
    {
        var text = Node<Text>(x, y, w, h, parent);
        text.font = font;
        text.fontSize = size;
        text.color = color;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        text.text = content;
        text.gameObject.AddComponent<Outline>().effectDistance = new Vector2(2, -2);
        return text;
    }

    void Hotspot(float x, float y, float w, float h, System.Action action, string label = null,
                 Color color = default, RectTransform parent = null)
    {
        var image = Box(x, y, w, h, color, parent); // sans couleur = zone invisible sur la maquette
        image.gameObject.AddComponent<Button>().onClick.AddListener(() => action());
        if (label != null) Text_(label, x, y, w, h, 34, Color.white, parent);
    }
}
