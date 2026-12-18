using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Menus + interface de jeu. Démarre tout seul quand on appuie sur Play.
// Les positions sont en pixels, mesurées sur tes maquettes (origine en haut à gauche).
public class BoltApp : MonoBehaviour
{
    // ---------- Réglages du plateau (mesurés sur le nouveau plateau, en pixels, origine en haut à gauche) ----------

    // Taille de référence : l'image "board" est affichée à cette taille, toutes les positions en dépendent
    const float PlateauL = 1455, PlateauH = 814;

    // Image du dos de carte dans Resources/BOLT (cartes qui sortent de la pioche, main de l'adversaire)
    const string DosCarte = "DosDeCartes";

    // Boutons "Quitter" (haut gauche, sous la barre de PA adverse) et "Fin de tour" (bas droite, au-dessus de la
    // barre de PA du joueur) : collés au bord de l'écran avec un petit espace, et un petit espace avec la barre de PA.
    const float BoutonL = 205, BoutonH = 62, MargeBord = 6, EcartBarrePA = 12;
    const float BasBarrePAAdverse = 121, HautBarrePAJoueur = 704;

    const float TailleCarte = 118;                                        // cartes posées sur le terrain
    const float TailleMain = 128, MainY = 753, MainLargeur = 760, MainPasMax = 140;
    const float TailleMainAdverse = 100, MainAdverseY = 38, MainAdverseLargeur = 520, MainAdversePasMax = 64;
    const float LimiteMain = 683;                                         // carte lâchée au-dessus de cette ligne = jouée
    const float MessageY = 131;
    static readonly Vector2 Pioche = new Vector2(1236, 416);              // la benne
    static readonly Vector2 Defausse = new Vector2(240, 414);             // l'incinérateur
    static readonly Vector2 PortraitAdverse = new Vector2(1345, 100), PortraitJoueur = new Vector2(108, 720);
    // PV : dans le cercle du portrait, à côté du robot
    static readonly Vector2 PVAdverse = new Vector2(1283, 62), PVJoueur = new Vector2(168, 676);
    const int TaillePV = 56;
    static readonly float[] PAJoueurX = { 1192.5f, 1257.5f, 1322.5f, 1388.5f };
    const float PAJoueurY = 751, TaillePA = 50;

    static Vector2 WeaponSlot(bool foe, int i) =>
        foe ? new Vector2(451.5f + i * 135.1f, 224.5f) : new Vector2(434 + i * 135.8f, 584.5f);
    static Vector2 ShieldSlot(bool foe, int i) =>
        foe ? new Vector2(816 + i * 136, 369.5f) : new Vector2(473 + i * 135, 435.5f);

    static readonly Color Or = new Color(0.82f, 0.62f, 0.22f);
    static readonly Color Fond = new Color(0.1f, 0.1f, 0.1f, 0.92f);
    static readonly Color Erreur = new Color(1f, 0.52f, 0.42f);
    static readonly Color Degats = new Color(1f, 0.25f, 0.2f);
    static readonly Color Parade = new Color(0.45f, 0.85f, 1f);
    static readonly Color Refus = new Color(1f, 0.55f, 0.55f);
    static readonly Color PADepense = new Color(0.08f, 0.05f, 0.03f, 0.82f);

    struct Pose
    {
        public Vector2 pos;
        public float rot;
        public Pose(Vector2 p, float r) { pos = p; rot = r; }
    }

    BoltRules rules;
    CanvasScaler scaler;
    RectTransform stage, fx, layer; // stage = décor qu'on redessine, fx = animations et VFX, layer = bandeaux et menu défilant
    Image fade;
    Font font;
    Texture2D dot;
    BoltSfx sfx;
    BoltVfx vfx;
    bool busy;  // tour en cours de résolution
    int anims;  // animations du joueur en cours
    bool Locked => busy || anims > 0;
    Card kit, first;
    string message = "";
    bool messageError;
    int shownAp;
    Text messageText, deckText, discardText;
    VfxHandle selectionAura, hintAura;
    readonly Dictionary<Card, GameObject> handViews = new Dictionary<Card, GameObject>();
    readonly Dictionary<RectTransform, Card> targets = new Dictionary<RectTransform, Card>();
    readonly Dictionary<Card, RectTransform> views = new Dictionary<Card, RectTransform>(); // toutes les cartes dessinées
    readonly Dictionary<Card, Pose> lastPoses = new Dictionary<Card, Pose>();
    readonly HashSet<Card> hidden = new HashSet<Card>(); // cartes en cours d'animation, pas dessinées sur le plateau
    readonly Dictionary<Robot, Text> hpTexts = new Dictionary<Robot, Text>();
    readonly Dictionary<Robot, int> shownHp = new Dictionary<Robot, int>();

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
        if (cam == null) cam = new GameObject("Camera", typeof(Camera), typeof(AudioListener)).GetComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.07f, 0.06f, 0.05f);

        var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        go.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        scaler = go.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        stage = Layer("Stage", go.transform);
        fx = Layer("Effets", go.transform);
        layer = Layer("Layer", go.transform);

        // Fondu au noir entre les écrans
        fade = new GameObject("Fondu", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        var fadeRect = fade.rectTransform;
        fadeRect.SetParent(go.transform, false);
        fadeRect.anchorMin = Vector2.zero;
        fadeRect.anchorMax = Vector2.one;
        fadeRect.offsetMin = fadeRect.offsetMax = Vector2.zero;
        fade.color = Color.black;
        fade.raycastTarget = false;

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

        sfx = new BoltSfx(gameObject);
        vfx = new BoltVfx();

        MainMenu();
    }

    static RectTransform Layer(string name, Transform parent)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    // ---------- Menus ----------

    // cover = l'image remplit tout l'écran (quitte à rogner un peu), sinon elle tient en entier
    void Screen_(string background, float width, float height, bool cover)
    {
        StopAllCoroutines();
        busy = false;
        anims = 0;
        kit = first = null;
        hidden.Clear();
        lastPoses.Clear();
        selectionAura = hintAura = null;
        scaler.referenceResolution = stage.sizeDelta = fx.sizeDelta = layer.sizeDelta = new Vector2(width, height);
        scaler.screenMatchMode = cover ? CanvasScaler.ScreenMatchMode.Shrink : CanvasScaler.ScreenMatchMode.Expand;
        stage.anchoredPosition = fx.anchoredPosition = Vector2.zero;
        ClearFx();
        ClearLayer();
        Clear();
        Picture(background, width / 2, height / 2, width, height);
        fade.transform.SetAsLastSibling();
        StartCoroutine(FadeIn());
    }

    IEnumerator FadeIn()
    {
        fade.gameObject.SetActive(true);
        yield return Tween(0.3f, u => fade.color = new Color(0, 0, 0, 1 - Ease.OutCubic(u)));
        fade.gameObject.SetActive(false);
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
        Screen_("board", PlateauL, PlateauH, false);
        rules = new BoltRules(tutorial);
        shownHp.Clear();
        shownHp[rules.me] = rules.me.hp;
        shownHp[rules.foe] = rules.foe.hp;
        shownAp = rules.ap;
        message = "Glisse une carte sur le terrain ou touche la benne pour piocher.";
        messageError = false;
        StartCoroutine(Intro());
    }

    // Distribution : les 5 cartes de chaque joueur sortent de la benne une par une
    IEnumerator Intro()
    {
        busy = true;
        var mine = new List<Card>(rules.hand);
        var theirs = new List<Card>(rules.foeHand);
        foreach (Card c in mine) hidden.Add(c);
        foreach (Card c in theirs) hidden.Add(c);
        Refresh();
        yield return new WaitForSeconds(0.35f);
        for (int i = 0; i < Mathf.Max(mine.Count, theirs.Count); i++)
        {
            if (i < mine.Count) StartCoroutine(DrawAnim(mine[i], false, i == 0));
            yield return new WaitForSeconds(0.08f);
            if (i < theirs.Count) StartCoroutine(DrawAnim(theirs[i], true, false));
            yield return new WaitForSeconds(0.08f);
        }
        yield return new WaitForSeconds(0.6f);
        yield return Banner("Tour du joueur");
        busy = false;
    }

    Vector2 WeaponPos(Robot r, int i) => WeaponSlot(r == rules.foe, i);
    Vector2 ShieldPos(Robot r, int i) => ShieldSlot(r == rules.foe, i);
    Vector2 Portrait(Robot r) => r == rules.foe ? PortraitAdverse : PortraitJoueur;
    Vector2 PVPos(Robot r) => r == rules.foe ? PVAdverse : PVJoueur;
    // Les dégâts s'affichent à côté du portrait, du côté du plateau
    Vector2 DamagePopupPos(Robot r) => Portrait(r) + (r == rules.foe ? new Vector2(-110, 110) : new Vector2(120, -55));

    static Vector2 HandPos(int i, int n)
    {
        float step = Mathf.Min(MainPasMax, MainLargeur / Mathf.Max(1, n));
        return new Vector2(PlateauL / 2 + (i - (n - 1) / 2f) * step, MainY);
    }

    // Main adverse : en éventail en haut de l'écran, à l'envers (l'adversaire la tient face à lui)
    static Vector2 FoeHandPos(int i, int n)
    {
        float step = Mathf.Min(MainAdversePasMax, MainAdverseLargeur / Mathf.Max(1, n));
        float k = i - (n - 1) / 2f;
        return new Vector2(PlateauL / 2 + k * step, MainAdverseY - Mathf.Abs(k) * 2.5f);
    }

    static float FoeHandAngle(int i, int n) => 180 + (i - (n - 1) / 2f) * Mathf.Min(6f, 40f / Mathf.Max(1, n));

    // La carte tourne pour montrer les utilisations restantes
    static float CardAngle(Card c) => c.uses > 0 ? 90 * (BoltRules.Durability - c.uses) : 0;

    void Refresh()
    {
        // Où étaient les cartes : si leur place change, elles glissent de l'ancienne vers la nouvelle
        lastPoses.Clear();
        foreach (var pair in views)
            if (pair.Value) lastPoses[pair.Key] = new Pose(GetPos(pair.Value), pair.Value.localEulerAngles.z);
        Clear();
        Picture("board", W / 2, H / 2, W, H);

        // PA dépensés : pastilles sombres sur les PA du joueur (celles qu'on vient de dépenser apparaissent en "pop")
        int spent = BoltRules.TurnAP - rules.ap, already = BoltRules.TurnAP - shownAp;
        for (int i = 0; i < spent && i < PAJoueurX.Length; i++)
        {
            var d = Raw(dot, PAJoueurX[i], PAJoueurY, TaillePA, TaillePA, PADepense);
            if (i >= already) StartCoroutine(Pop(d.rectTransform, 1.8f, 0.3f));
        }
        shownAp = rules.ap;

        foreach (Robot r in new[] { rules.foe, rules.me })
        {
            Vector2 p = PVPos(r);
            hpTexts[r] = Text_(ShownHp(r).ToString(), p.x, p.y, 120, 70, TaillePV, Color.white);
        }

        Row(rules.foe, true);
        Row(rules.me, true);
        Row(rules.foe, false);
        Row(rules.me, false);

        // Main de l'adversaire : dos de cartes, mise à jour en temps réel
        int m = rules.foeHand.Count;
        for (int i = 0; i < m; i++)
        {
            Card c = rules.foeHand[i];
            if (hidden.Contains(c)) continue;
            var back = Raw(Back, 0, 0, TailleMainAdverse, TailleMainAdverse, BackTint);
            Place(c, back.rectTransform, FoeHandPos(i, m), FoeHandAngle(i, m));
        }

        // Main du joueur
        int n = rules.hand.Count;
        for (int i = 0; i < n; i++)
        {
            Card c = rules.hand[i];
            if (hidden.Contains(c)) continue;
            var view = View(c, HandPos(i, n), TailleMain, CardAngle(c));
            view.click = () => Browse(rules.hand, c, "Main");
            view.drop = s => Drop(c, s);
            view.move = (v, s) => DragHint(c, v, s);
            handViews[c] = view.gameObject;
        }

        // Pioche (la benne)
        Hotspot(Pioche.x, Pioche.y + 12, 300, 170, OnDeck);
        deckText = Text_("Pioche : " + rules.deck.Count, Pioche.x, 531, 220, 36, 22, Color.white);

        // Défausse (l'incinérateur) : la dernière carte reste visible
        Card top = null;
        int discarded = 0;
        foreach (Card c in rules.discard)
            if (!hidden.Contains(c)) { top = c; discarded++; }
        if (top != null) Picture(top.image, Defausse.x, Defausse.y, 90, 90);
        Hotspot(Defausse.x + 8, Defausse.y + 8, 175, 170, OnDiscard);
        discardText = Text_("Défausse : " + discarded, Defausse.x, 523, 220, 36, 22, Color.white);

        Hotspot(W - MargeBord - BoutonL / 2, HautBarrePAJoueur - EcartBarrePA - BoutonH / 2, BoutonL, BoutonH,
                () => { if (!Locked) StartCoroutine(EndTurn()); }, "Fin de tour", Or);
        Hotspot(MargeBord + BoutonL / 2, BasBarrePAAdverse + EcartBarrePA + BoutonH / 2, BoutonL, BoutonH,
                () => { if (!Locked) StartCoroutine(Forfeit()); }, "Quitter", Or);

        messageText = Text_(message, W / 2, MessageY, 1100, 40, 24, messageError ? Erreur : Color.white);
        UpdateSelectionAura();
    }

    int ShownHp(Robot r) => shownHp.TryGetValue(r, out int hp) ? hp : r.hp;

    void Row(Robot r, bool weapons)
    {
        var cards = weapons ? r.weapons : r.shields;
        for (int i = 0; i < cards.Count; i++)
        {
            Card c = cards[i];
            if (hidden.Contains(c)) continue;
            var view = View(c, weapons ? WeaponPos(r, i) : ShieldPos(r, i), TailleCarte, CardAngle(c));
            view.click = () => Touch(c);
            targets[(RectTransform)view.transform] = c;
        }
    }

    CardView View(Card c, Vector2 p, float size, float rot)
    {
        var image = Picture(c.image, p.x, p.y, size, size);
        image.raycastTarget = true;
        Place(c, image.rectTransform, p, rot);
        return image.gameObject.AddComponent<CardView>();
    }

    // Range la carte à sa place ; si elle était ailleurs juste avant, elle y glisse en douceur
    void Place(Card c, RectTransform rect, Vector2 p, float rot)
    {
        SetPos(rect, p);
        rect.localEulerAngles = new Vector3(0, 0, rot);
        views[c] = rect;
        if (lastPoses.TryGetValue(c, out Pose last) &&
            ((last.pos - p).sqrMagnitude > 4 || Mathf.Abs(Mathf.DeltaAngle(last.rot, rot)) > 1))
            StartCoroutine(Glide(rect, last, p, rot));
    }

    IEnumerator Glide(RectTransform r, Pose from, Vector2 to, float rot)
    {
        float end = from.rot + Mathf.DeltaAngle(from.rot, rot);
        yield return Tween(0.22f, u =>
        {
            float e = Ease.OutCubic(u);
            SetPos(r, Vector2.LerpUnclamped(from.pos, to, e));
            r.localEulerAngles = new Vector3(0, 0, Mathf.LerpUnclamped(from.rot, end, e));
        }, r);
    }

    Pose PoseOf(Card c) =>
        views.TryGetValue(c, out RectTransform r) && r ? new Pose(GetPos(r), r.localEulerAngles.z) : new Pose(new Vector2(W / 2, H / 2), 0);

    List<Card> BoardCards()
    {
        var all = new List<Card>(rules.foe.weapons);
        all.AddRange(rules.foe.shields);
        all.AddRange(rules.me.weapons);
        all.AddRange(rules.me.shields);
        return all;
    }

    // Halo autour du kit en attente, puis du 1er équipement choisi
    void UpdateSelectionAura()
    {
        Card selected = first ?? kit;
        if (selected != null && views.TryGetValue(selected, out RectTransform r) && r)
        {
            float size = r.sizeDelta.x * 2.2f;
            if (selectionAura == null || !selectionAura.Alive)
                selectionAura = vfx.Spawn("vfx_surbrillance", fx, GetPos(r), size, true);
            else Follow(selectionAura, GetPos(r), size);
        }
        else
        {
            if (selectionAura != null) selectionAura.Stop();
            selectionAura = null;
        }
    }

    // Menu défilant : toutes les cartes de la liste, on commence sur la carte touchée
    void Browse(List<Card> cards, Card current, string title)
    {
        if (Locked || cards.Count == 0) return;
        ClearLayer();
        ClearHint();
        const float slot = 540, size = 500, height = 580;
        float pad = (W - slot) / 2;

        var group = Node<CanvasGroup>(W / 2, H / 2, W, H, layer);
        var menu = (RectTransform)group.transform;
        // Toucher en dehors des cartes ferme le menu
        Box(W / 2, H / 2, W, H, Fond, menu).gameObject.AddComponent<Button>().onClick.AddListener(ClearLayer);
        Text_(title + " (" + cards.Count + ")", W / 2, 60, 900, 70, 44, Or, menu);
        Text_("Fais glisser pour parcourir", W / 2, H - 50, 1200, 50, 26, Color.white, menu);
        Hotspot(W - 130, 60, 200, 64, ClearLayer, "Fermer", Or, menu);

        var view = Box(W / 2, H / 2, W, height, Color.clear, menu);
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
            rect.localEulerAngles = new Vector3(0, 0, CardAngle(cards[i]));
            image.texture = Tex(cards[i].image);

            var cardView = image.gameObject.AddComponent<CardView>();
            cardView.scroll = scroll;
            if (inHand)
            {
                Card card = cards[i];
                cardView.lift = v => Lift(v, card);
            }
        }

        // Ouverture en fondu
        StartCoroutine(Tween(0.18f, u =>
        {
            group.alpha = u;
            menu.localScale = Vector3.one * Mathf.Lerp(0.96f, 1f, Ease.OutCubic(u));
        }, menu));
    }

    // Appui long sur une carte du menu : le menu se ferme, la carte suit le doigt comme si on la glissait de la main
    void Lift(CardView view, Card c)
    {
        var rect = (RectTransform)view.transform;
        rect.SetParent(layer, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(TailleMain, TailleMain);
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
        view.move = (v, p) => DragHint(c, v, p);
        view.idle = () => { ClearLayer(); Refresh(); };
    }

    Vector2 ToBoard(Vector2 screen)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(stage, screen, null, out Vector2 local);
        return new Vector2(local.x + W / 2, H / 2 - local.y);
    }

    Card TargetAt(Vector2 screen)
    {
        Card target = null;
        foreach (var pair in targets)
            if (pair.Key && RectTransformUtility.RectangleContainsScreenPoint(pair.Key, screen, null)) target = pair.Value;
        return target;
    }

    // Pendant qu'on glisse une carte : l'emplacement où elle ira s'illumine, la carte rougit si elle est injouable
    void DragHint(Card c, CardView view, Vector2 screen)
    {
        bool onBoard = ToBoard(screen).y < LimiteMain;
        bool playable = !Locked && rules.Refusal(c) == null;
        var image = view ? view.GetComponent<RawImage>() : null;
        if (image) image.color = onBoard && !playable ? Refus : Color.white;

        bool show = false;
        Vector2 spot = Vector2.zero;
        if (onBoard && playable)
        {
            if (c.kind == Kind.Arme) { spot = WeaponPos(rules.me, rules.me.weapons.Count); show = true; }
            else if (c.kind == Kind.Bouclier) { spot = ShieldPos(rules.me, rules.me.shields.Count); show = true; }
            else
            {
                Card t = TargetAt(screen);
                if (t != null && views.TryGetValue(t, out RectTransform tr) && tr) { spot = GetPos(tr); show = true; }
            }
        }

        if (!show) { if (hintAura != null) hintAura.Show(false); return; }
        if (hintAura == null || !hintAura.Alive)
            hintAura = vfx.Spawn("vfx_surbrillance", fx, spot, TailleCarte * 2.2f, true, true, new Color(1, 1, 1, 0.8f));
        else
        {
            Follow(hintAura, spot, TailleCarte * 2.2f);
            hintAura.Show(true);
        }
    }

    void ClearHint()
    {
        if (hintAura != null) hintAura.Stop();
        hintAura = null;
    }

    void Drop(Card c, Vector2 screen)
    {
        ClearHint();
        if (Locked) { Refresh(); return; }

        Card target = TargetAt(screen);
        Vector2 p = ToBoard(screen);
        if (p.y >= LimiteMain) { Refresh(); return; } // relâchée sur la main : elle y retourne en glissant

        string refusal = rules.Refusal(c);
        if (refusal != null) Refuse(c, refusal);
        else if (c.kind == Kind.Laser)
        {
            if (target == null) { Refuse(c, "Lâche le laser sur une arme ou un bouclier"); return; }
            Pose t = PoseOf(target);
            rules.Laser(c, target);
            message = "";
            messageError = false;
            Animate(LaserAnim(c, target, p, t), AfterAction);
        }
        else if (c.kind == Kind.Kit)
        {
            kit = c;
            first = target;
            sfx.Play("place_card", 0.5f);
            Say(first == null ? "Touche les 2 équipements à échanger" : "Touche le 2e équipement");
        }
        else
        {
            rules.Equip(c);
            message = "";
            messageError = false;
            Animate(PlaceAnim(c, p), AfterAction);
        }
    }

    // Carte injouable : elle retourne dans la main en rougissant, le message tremble
    void Refuse(Card c, string why)
    {
        Error(why);
        if (views.TryGetValue(c, out RectTransform r) && r)
        {
            var image = r.GetComponent<RawImage>();
            StartCoroutine(Tween(0.5f, u => image.color = Color.Lerp(Refus, Color.white, u), image));
        }
    }

    void Touch(Card c)
    {
        if (Locked) return;
        if (kit == null) { Browse(BoardCards(), c, "Terrain"); return; }
        if (first == null) { first = c; sfx.Play("place_card", 0.4f); Say("Touche le 2e équipement"); return; }
        if (first == c) return;
        Card k = kit, a = first;
        Pose kitPose = PoseOf(k);
        bool done = rules.Swap(k, a, c);
        kit = first = null;
        if (done)
        {
            message = "";
            messageError = false;
            Animate(SwapAnim(k, kitPose, a, c), AfterAction);
        }
        else Error("Échange impossible");
    }

    void OnDeck()
    {
        if (Locked) return;
        if (rules.Draw())
        {
            message = "";
            messageError = false;
            Animate(DrawSequence(rules.hand[rules.hand.Count - 1], false), AfterAction);
        }
        else
        {
            Error(rules.ap < 1 ? "Plus de PA pour piocher" : "La pioche est vide");
            if (deckText) StartCoroutine(ShakeRect(deckText.rectTransform, 8, 0.3f));
        }
    }

    void OnDiscard()
    {
        if (Locked) return;
        if (rules.discard.Count == 0)
        {
            Say("La défausse est vide");
            if (discardText) StartCoroutine(ShakeRect(discardText.rectTransform, 8, 0.3f));
        }
        else Browse(rules.discard, rules.discard[rules.discard.Count - 1], "Défausse");
    }

    void Say(string text)
    {
        message = text;
        messageError = false;
        Refresh();
        if (messageText && text != "") StartCoroutine(Pop(messageText.rectTransform, 1.12f, 0.2f));
    }

    void Error(string text)
    {
        message = text;
        messageError = true;
        Refresh();
        if (messageText) StartCoroutine(ShakeRect(messageText.rectTransform, 9, 0.3f));
    }

    void AfterAction()
    {
        kit = first = null;
        Refresh();
        // Fin de tour automatique : plus de PA, ou plus rien à faire (pioche vide, main injouable)
        if (!busy && (rules.ap == 0 || !rules.CanAct())) StartCoroutine(EndTurn());
    }

    IEnumerator EndTurn()
    {
        busy = true;
        kit = first = null;
        ClearHint();
        message = "";
        messageError = false;
        Refresh();
        yield return new WaitForSeconds(0.4f);
        yield return Banner("Fin du tour");

        yield return Program(rules.me, rules.foe);
        if (rules.foe.hp == 0)
        {
            yield return Banner("Victoire !", true);
            MainMenu();
            yield break;
        }

        // Le joueur pioche une carte, ce qui termine son tour
        Card drawn = rules.DrawFree();
        if (drawn != null) yield return DrawSequence(drawn, false);
        message = "";
        Refresh();
        yield return Banner(rules.foe.weapons.Count > 0 ? "Tour adverse" : "Tour adverse (il passe)");

        // Pas d'IA : le bot lance seulement le programme d'attaque qu'il a déjà
        yield return Program(rules.foe, rules.me);
        if (rules.me.hp == 0)
        {
            yield return Banner("Défaite...", true);
            MainMenu();
            yield break;
        }

        // L'adversaire pioche à son tour : sa main grandit en haut de l'écran
        Card foeCard = rules.FoeDrawFree();
        if (foeCard != null) yield return DrawSequence(foeCard, true);

        message = "";
        yield return RefillAP();
        Refresh();
        yield return Banner("Tour du joueur");
        busy = false;
    }

    // Toutes les armes de l'attaquant frappent une par une, de gauche à droite
    IEnumerator Program(Robot attacker, Robot defender)
    {
        Card[] program = attacker.weapons.ToArray();
        for (int i = 0; i < program.Length && defender.hp > 0; i++)
            yield return AttackAnim(attacker, defender, program, i);
    }

    IEnumerator Forfeit()
    {
        busy = true;
        ClearHint();
        yield return Banner("Victoire de l'adversaire", true);
        MainMenu();
    }

    // ---------- Animations ----------

    void Animate(IEnumerator routine, System.Action then = null) => StartCoroutine(Run(routine, then));

    IEnumerator Run(IEnumerator routine, System.Action then)
    {
        anims++;
        yield return routine;
        anims = Mathf.Max(0, anims - 1);
        then?.Invoke();
    }

    IEnumerator DrawSequence(Card c, bool foe)
    {
        if (rules.reshuffled)
        {
            rules.reshuffled = false;
            yield return ReshuffleAnim();
        }
        yield return DrawAnim(c, foe, true);
    }

    // Pioche : la carte sort de la benne face cachée, vole vers la main en grossissant et se retourne
    IEnumerator DrawAnim(Card c, bool foe, bool withFx)
    {
        hidden.Add(c);
        Refresh();
        List<Card> list = foe ? rules.foeHand : rules.hand;
        int i = list.IndexOf(c), n = list.Count;
        if (i < 0) { hidden.Remove(c); yield break; }
        Vector2 to = foe ? FoeHandPos(i, n) : HandPos(i, n);
        float size = foe ? TailleMainAdverse : TailleMain;
        float startRot = foe ? 180 : 0, endRot = foe ? FoeHandAngle(i, n) : CardAngle(c);
        float arc = foe ? 60 : 120;

        sfx.Play("take_card", foe ? 0.6f : 1f);
        if (withFx) vfx.Spawn("vfx_pioche", fx, Pioche, 300);
        var img = Flying(Back, Pioche, 96, startRot);
        var r = img.rectTransform;
        bool face = false;
        yield return Tween(0.5f, u =>
        {
            float e = Ease.InOutCubic(u);
            SetPos(r, Vector2.LerpUnclamped(Pioche, to, e) + new Vector2(0, -Mathf.Sin(u * Mathf.PI) * arc));
            float s = Mathf.Lerp(96, size, e) * (1 + 0.2f * Mathf.Sin(u * Mathf.PI));
            r.sizeDelta = new Vector2(s, s);
            r.localEulerAngles = new Vector3(0, 0, Mathf.LerpAngle(startRot, endRot, e) - (foe ? 0 : 14 * Mathf.Sin(u * Mathf.PI)));
            if (!foe)
            {
                // Retournement : la carte s'aplatit, change de face à mi-chemin, puis se redéplie
                r.localScale = new Vector3(Mathf.Max(0.02f, Mathf.Abs(Mathf.Cos(u * Mathf.PI))), 1, 1);
                if (!face && u >= 0.5f)
                {
                    face = true;
                    img.texture = Tex(c.image);
                    img.color = Color.white;
                }
            }
        }, r);
        if (r) Destroy(r.gameObject);
        hidden.Remove(c);
        Refresh();
        if (views.TryGetValue(c, out RectTransform v) && v) StartCoroutine(Pop(v, 1.2f, 0.22f));
    }

    // Défausse remélangée : des dos de cartes volent de l'incinérateur vers la benne
    IEnumerator ReshuffleAnim()
    {
        message = "La défausse a été remélangée dans la pioche";
        messageError = false;
        Refresh();
        sfx.Play("take_card", 0.8f);
        const int count = 6;
        for (int k = 0; k < count; k++) StartCoroutine(FlyBack(Defausse, Pioche, 0.38f, k * 0.05f));
        yield return new WaitForSeconds(0.38f + count * 0.05f);
        vfx.Spawn("vfx_pioche", fx, Pioche, 300);
        if (deckText) StartCoroutine(Pop(deckText.rectTransform, 1.4f, 0.3f));
    }

    IEnumerator FlyBack(Vector2 from, Vector2 to, float duration, float delay)
    {
        yield return new WaitForSeconds(delay);
        var img = Flying(Back, from, 80, Random.Range(-20f, 20f));
        var r = img.rectTransform;
        float spin = Random.Range(-180f, 180f);
        yield return Tween(duration, u =>
        {
            float e = Ease.InOutCubic(u);
            SetPos(r, Vector2.LerpUnclamped(from, to, e) + new Vector2(0, -Mathf.Sin(u * Mathf.PI) * 120));
            r.localEulerAngles = new Vector3(0, 0, spin * e);
        }, r);
        if (r) Destroy(r.gameObject);
    }

    // Pose : la carte vole jusqu'à son emplacement, grossit puis claque sur le terrain
    IEnumerator PlaceAnim(Card c, Vector2 from)
    {
        hidden.Add(c);
        Refresh();
        bool weapon = c.kind == Kind.Arme;
        int slot = (weapon ? rules.me.weapons : rules.me.shields).IndexOf(c);
        Vector2 to = weapon ? WeaponPos(rules.me, slot) : ShieldPos(rules.me, slot);
        var pose = vfx.Spawn("vfx_pose", fx, to, TailleCarte * 2.6f, false, false);
        var img = Flying(Tex(c.image), from, TailleMain * 1.18f, 0);
        var r = img.rectTransform;
        float big = TailleCarte * 1.35f;

        sfx.Play("place_card"); // le son culmine au moment où la carte touche le terrain
        yield return Tween(0.2f, u =>
        {
            float e = Ease.OutCubic(u);
            SetPos(r, Vector2.LerpUnclamped(from, to, e));
            r.sizeDelta = Vector2.one * Mathf.Lerp(TailleMain * 1.18f, big, e);
        }, r);
        yield return Tween(0.08f, u => r.sizeDelta = Vector2.one * Mathf.Lerp(big, TailleCarte * 0.92f, Ease.InCubic(u)), r);
        if (pose != null) { pose.rect.SetAsLastSibling(); pose.Play(); }
        Shake(5, 0.15f);
        yield return Tween(0.16f, u => r.sizeDelta = Vector2.one * Mathf.LerpUnclamped(TailleCarte * 0.92f, TailleCarte, Ease.OutBack(u)), r);
        if (r) Destroy(r.gameObject);
        hidden.Remove(c);
        Refresh();
    }

    // Laser : le laser file sur sa cible, la touche, puis les deux cartes brûlent dans l'incinérateur
    IEnumerator LaserAnim(Card laser, Card target, Vector2 from, Pose t)
    {
        hidden.Add(laser);
        hidden.Add(target);
        var targetImg = Flying(Tex(target.image), t.pos, TailleCarte, t.rot);
        var laserImg = Flying(Tex(laser.image), from, TailleMain, 0);
        Refresh();
        var hit = vfx.Spawn("vfx_impact_perforant", fx, t.pos, 320, false, false);
        var lr = laserImg.rectTransform;

        sfx.Play("attack");
        yield return Tween(0.28f, u =>
        {
            SetPos(lr, Vector2.LerpUnclamped(from, t.pos, Ease.InCubic(u)));
            lr.sizeDelta = Vector2.one * Mathf.Lerp(TailleMain, TailleCarte, u);
        }, lr);
        if (hit != null) { hit.rect.SetAsLastSibling(); hit.Play(); }
        Shake(10, 0.25f);
        yield return Tween(0.22f, u => targetImg.color = Color.Lerp(Degats, Color.white, u), targetImg);
        StartCoroutine(Run(DiscardFrom(target, targetImg), null));
        yield return DiscardFrom(laser, laserImg, 0.12f);
    }

    // Kit : les deux équipements échangent leur place en glissant, le kit part à la défausse
    IEnumerator SwapAnim(Card kitCard, Pose kitPose, Card a, Card b)
    {
        hidden.Add(kitCard);
        var kitImg = Flying(Tex(kitCard.image), kitPose.pos, TailleMain, 0);
        Refresh();
        sfx.Play("place_card");
        yield return new WaitForSeconds(0.22f);
        foreach (Card c in new[] { a, b })
            if (views.TryGetValue(c, out RectTransform r) && r)
            {
                vfx.Spawn("vfx_pose", fx, GetPos(r), TailleCarte * 2.6f);
                StartCoroutine(Pop(r, 1.25f, 0.25f));
            }
        Shake(5, 0.15f);
        yield return DiscardFrom(kitCard, kitImg);
    }

    // Défausse : la carte part en tournoyant dans l'incinérateur et s'y consume
    IEnumerator DiscardFrom(Card c, RawImage img, float delay = 0)
    {
        hidden.Add(c);
        if (delay > 0) yield return new WaitForSeconds(delay);
        if (!img)
        {
            hidden.Remove(c);
            Refresh();
            yield break;
        }
        var r = img.rectTransform;
        r.SetAsLastSibling();
        Vector2 from = GetPos(r);
        float size0 = r.sizeDelta.x, rot0 = r.localEulerAngles.z, spin = from.x > Defausse.x ? 220 : -220;
        var fire = vfx.Spawn("vfx_defausse", fx, Defausse + new Vector2(0, -70), 330, false, false);

        sfx.Play("trash_card"); // le son monte doucement et culmine quand la carte tombe dans le feu
        yield return Tween(0.5f, u =>
        {
            float e = Ease.InOutCubic(u);
            SetPos(r, Vector2.LerpUnclamped(from, Defausse, e) + new Vector2(0, -Mathf.Sin(u * Mathf.PI) * 100));
            r.sizeDelta = Vector2.one * Mathf.Lerp(size0, 84, Ease.InCubic(u));
            r.localEulerAngles = new Vector3(0, 0, rot0 + spin * Ease.InCubic(u));
        }, r);
        if (fire != null) { fire.rect.SetAsLastSibling(); fire.Play(); }
        Shake(4, 0.12f);
        yield return Tween(0.18f, u =>
        {
            r.sizeDelta = Vector2.one * Mathf.Lerp(84, 50, u);
            img.color = new Color(1, 1 - 0.5f * u, 1 - 0.8f * u, 1 - u);
        }, r);
        if (r) Destroy(r.gameObject);
        hidden.Remove(c);
        Refresh();
        if (discardText) StartCoroutine(Pop(discardText.rectTransform, 1.4f, 0.25f));
    }

    static string ImpactFx(Attaque type) =>
        type == Attaque.Tranchant ? "vfx_impact_tranchant" :
        type == Attaque.Perforant ? "vfx_impact_perforant" : "vfx_impact_contondant";

    // Attaque : surbrillance + la carte grossit et frétille, prend son élan, fonce sur la cible,
    // impact (VFX selon le type d'arme, ou parade du bouclier), recul, puis retour à sa place
    IEnumerator AttackAnim(Robot attacker, Robot defender, Card[] program, int i)
    {
        Card w = program[i];
        int slot = attacker.weapons.IndexOf(w);
        if (slot < 0) yield break;
        bool mine = attacker == rules.me;
        Vector2 home = WeaponPos(attacker, slot);
        float rot0 = CardAngle(w);
        Card shield = defender.shields.Count > 0 ? defender.shields[0] : null;
        float shieldRot = shield != null ? CardAngle(shield) : 0;
        Vector2 shieldPos = ShieldPos(defender, 0), portrait = Portrait(defender);
        Vector2 target = shield != null ? shieldPos : portrait;
        bool parry = shield != null && shield.type != w.type;

        // La carte quitte le plateau pour être animée au-dessus
        hidden.Add(w);
        var img = Flying(Tex(w.image), home, TailleCarte, rot0);
        var r = img.rectTransform;
        Refresh();
        var aura = vfx.Spawn("vfx_surbrillance", fx, home, TailleCarte * 2.2f, true);
        if (aura != null) aura.rect.SetSiblingIndex(r.GetSiblingIndex()); // le halo passe derrière la carte
        var hitFx = vfx.Spawn(parry ? "vfx_bouclier" : ImpactFx(w.type), fx, target, parry ? 300 : 320, false, false);
        var hurtFx = parry ? null : vfx.Spawn("vfx_degats", fx, portrait, 330, false, false);

        // 1) Surbrillance : la carte grossit, se soulève vers la cible et frétille
        Vector2 dir = (target - home).normalized;
        float big = TailleCarte * 1.35f;
        Vector2 up = home + dir * 16;
        yield return Tween(0.32f, u =>
        {
            float e = Ease.OutBack(u);
            float s = Mathf.LerpUnclamped(TailleCarte, big, e);
            Vector2 p = Vector2.LerpUnclamped(home, up, e);
            r.sizeDelta = Vector2.one * s;
            SetPos(r, p);
            r.localEulerAngles = new Vector3(0, 0, rot0 + Mathf.Sin(u * Mathf.PI * 4) * 6 * (1 - u));
            Follow(aura, p, s * 2.2f);
        }, r);
        yield return new WaitForSeconds(0.1f);

        // 2) Prise d'élan puis 3) charge
        if (!parry) sfx.Play("attack"); // le son culmine au moment de l'impact
        Vector2 back = home - dir * 22, hit = target - dir * 70;
        yield return Tween(0.13f, u =>
        {
            Vector2 p = Vector2.LerpUnclamped(up, back, Ease.OutCubic(u));
            SetPos(r, p);
            Follow(aura, p, big * 2.2f);
        }, r);
        yield return Tween(0.15f, u =>
        {
            Vector2 p = Vector2.LerpUnclamped(back, hit, Ease.InCubic(u));
            SetPos(r, p);
            Follow(aura, p, big * 2.2f);
        }, r);

        // 4) Impact
        int hpBefore = defender.hp;
        AttackResult res = rules.Attack(attacker, defender, program, i);
        message = (mine ? "Arme " : "Adversaire, arme ") + (i + 1) + " : " + res.text;
        messageError = false;
        if (hitFx != null) { hitFx.rect.SetAsLastSibling(); hitFx.Play(); }
        if (res.parried)
        {
            sfx.Play("attack_shield");
            Popup("Paré !", target + new Vector2(0, -80), Parade, 46);
            Shake(6, 0.18f);
        }
        else
        {
            if (hurtFx != null) { hurtFx.rect.SetAsLastSibling(); hurtFx.Play(); }
            Popup("-" + res.damage, DamagePopupPos(defender), Degats, 64);
            Shake(14, 0.32f);
            StartCoroutine(HpAnim(defender, hpBefore, defender.hp));
        }
        if (res.combo > 0) Popup("COMBO +" + res.combo, hit + new Vector2(0, -100), Or, 42);

        if (res.shieldBroken && shield != null)
        {
            hidden.Add(shield);
            var shieldImg = Flying(Tex(shield.image), shieldPos, TailleCarte, shieldRot);
            StartCoroutine(Run(DiscardFrom(shield, shieldImg, 0.2f), null));
        }
        Refresh(); // PV, message, et le bouclier qui a paré tourne d'un cran
        if (res.parried && !res.shieldBroken && views.TryGetValue(shield, out RectTransform sr) && sr)
            StartCoroutine(Pop(sr, 1.25f, 0.3f));

        // Recul après le choc
        Vector2 recoil = hit - dir * 36;
        yield return Tween(0.12f, u =>
        {
            Vector2 p = Vector2.LerpUnclamped(hit, recoil, Ease.OutCubic(u));
            SetPos(r, p);
            Follow(aura, p, big * 2.2f);
        }, r);
        yield return new WaitForSeconds(0.12f);

        // 5) Retour à sa place, ou à la défausse si l'arme est usée
        StartCoroutine(FadeOut(aura, 0.25f));
        if (res.weaponBroken) yield return DiscardFrom(w, img);
        else
        {
            float rot1 = CardAngle(w);
            int now = attacker.weapons.IndexOf(w);
            Vector2 dest = now >= 0 ? WeaponPos(attacker, now) : home;
            yield return Tween(0.3f, u =>
            {
                float e = Ease.InOutCubic(u);
                SetPos(r, Vector2.LerpUnclamped(recoil, dest, e));
                r.sizeDelta = Vector2.one * Mathf.Lerp(big, TailleCarte, e);
                r.localEulerAngles = new Vector3(0, 0, Mathf.LerpAngle(rot0, rot1, e));
            }, r);
            if (r) Destroy(r.gameObject);
            hidden.Remove(w);
            Refresh();
            if (views.TryGetValue(w, out RectTransform wr) && wr) StartCoroutine(Pop(wr, 1.12f, 0.2f));
        }
        yield return new WaitForSeconds(0.18f);
    }

    // Les PV défilent jusqu'à la nouvelle valeur, en rouge, avec un "pop"
    IEnumerator HpAnim(Robot robot, int from, int to)
    {
        Text label = HpText(robot);
        if (label) StartCoroutine(Pop(label.rectTransform, 1.6f, 0.35f));
        yield return Tween(0.4f, u =>
        {
            shownHp[robot] = Mathf.RoundToInt(Mathf.Lerp(from, to, u));
            Text t = HpText(robot);
            if (t)
            {
                t.text = shownHp[robot].ToString();
                t.color = Color.Lerp(Degats, Color.white, u * u);
            }
        });
        shownHp[robot] = to;
    }

    Text HpText(Robot robot) => hpTexts.TryGetValue(robot, out Text t) ? t : null;

    // Nouveau tour : les pastilles de PA dépensés disparaissent une par une
    IEnumerator RefillAP()
    {
        int spent = Mathf.Min(BoltRules.TurnAP - rules.ap, PAJoueurX.Length);
        var dots = new List<RectTransform>();
        for (int i = 0; i < spent; i++)
            dots.Add(Raw(dot, PAJoueurX[i], PAJoueurY, TaillePA, TaillePA, PADepense, fx).rectTransform);
        rules.ap = BoltRules.TurnAP;
        shownAp = rules.ap;
        Refresh();
        foreach (var d in dots)
        {
            StartCoroutine(ShrinkAway(d, 0.22f));
            yield return new WaitForSeconds(0.07f);
        }
        if (dots.Count > 0) yield return new WaitForSeconds(0.2f);
    }

    IEnumerator ShrinkAway(RectTransform r, float duration)
    {
        yield return Tween(duration, u => r.localScale = Vector3.one * (1 - Ease.InCubic(u)), r);
        if (r) Destroy(r.gameObject);
    }

    // Texte flottant (dégâts, parade, combo) : apparaît en "pop", monte et s'efface
    void Popup(string s, Vector2 p, Color color, int size) => StartCoroutine(PopupRoutine(s, p, color, size));

    IEnumerator PopupRoutine(string s, Vector2 p, Color color, int size)
    {
        var t = Text_(s, p.x, p.y, 500, size + 24, size, color, fx);
        t.fontStyle = FontStyle.Bold;
        var r = t.rectTransform;
        yield return Tween(0.95f, u =>
        {
            SetPos(r, p + new Vector2(0, -70 * Ease.OutCubic(u)));
            float scale = u < 0.15f ? Mathf.LerpUnclamped(0.3f, 1.3f, u / 0.15f) : Mathf.Lerp(1.3f, 1f, (u - 0.15f) / 0.25f);
            r.localScale = Vector3.one * scale;
            t.color = new Color(color.r, color.g, color.b, u < 0.65f ? 1 : 1 - (u - 0.65f) / 0.35f);
        }, r);
        if (r) Destroy(r.gameObject);
    }

    // Tremblement de l'écran (impacts)
    void Shake(float amplitude, float duration) => StartCoroutine(ShakeScreen(amplitude, duration));

    IEnumerator ShakeScreen(float amplitude, float duration)
    {
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            stage.anchoredPosition = fx.anchoredPosition = Random.insideUnitCircle * amplitude * (1 - t / duration);
            yield return null;
        }
        stage.anchoredPosition = fx.anchoredPosition = Vector2.zero;
    }

    IEnumerator ShakeRect(RectTransform r, float amplitude, float duration)
    {
        if (!r) yield break;
        Vector2 home = r.anchoredPosition;
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            if (!r) yield break;
            r.anchoredPosition = home + new Vector2(Mathf.Sin(t * 70) * amplitude * (1 - t / duration), 0);
            yield return null;
        }
        if (r) r.anchoredPosition = home;
    }

    // Change d'échelle puis revient à 1 avec un petit rebond
    IEnumerator Pop(RectTransform r, float from, float duration)
    {
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            if (!r) yield break;
            r.localScale = Vector3.one * Mathf.LerpUnclamped(from, 1f, Ease.OutBack(t / duration));
            yield return null;
        }
        if (r) r.localScale = Vector3.one;
    }

    IEnumerator FadeOut(VfxHandle h, float duration)
    {
        if (h == null || !h.Alive) yield break;
        yield return Tween(duration, u => h.image.color = new Color(1, 1, 1, 1 - u), h.rect);
        h.Stop();
    }

    static void Follow(VfxHandle h, Vector2 p, float size)
    {
        if (h == null || !h.Alive) return;
        SetPos(h.rect, p);
        h.rect.sizeDelta = new Vector2(size, size);
    }

    // Anime une valeur de 0 à 1 ; s'arrête tout seul si l'objet "guard" a été détruit entre-temps
    IEnumerator Tween(float duration, System.Action<float> step, Object guard = null)
    {
        bool guarded = !ReferenceEquals(guard, null);
        for (float t = 0; t < duration; t += Time.deltaTime)
        {
            if (guarded && !guard) yield break;
            step(t / duration);
            yield return null;
        }
        if (guarded && !guard) yield break;
        step(1);
    }

    // Le bandeau vit dans "layer" : redessiner le plateau ne peut plus le détruire en cours de route.
    // Il s'ouvre en rebondissant, le texte arrive par la gauche et repart par la droite.
    IEnumerator Banner(string text, bool big = false)
    {
        var band = Box(W / 2, H / 2, W, big ? 170 : 140, Fond, layer);
        var label = Text_(text, W / 2, H / 2, W - 100, 130, big ? 76 : 60, Or, layer);
        RectTransform br = band.rectTransform, lr = label.rectTransform;
        yield return Tween(0.2f, u =>
        {
            br.localScale = new Vector3(1, Mathf.Max(0, Ease.OutBack(u)), 1);
            if (!lr) return;
            SetPos(lr, new Vector2(W / 2 - 260 * (1 - Ease.OutCubic(u)), H / 2));
            label.color = new Color(Or.r, Or.g, Or.b, u);
        }, br);
        yield return new WaitForSeconds(big ? 1.3f : 0.7f);
        yield return Tween(0.2f, u =>
        {
            br.localScale = new Vector3(1, 1 - Ease.InCubic(u), 1);
            if (!lr) return;
            SetPos(lr, new Vector2(W / 2 + 260 * Ease.InCubic(u), H / 2));
            label.color = new Color(Or.r, Or.g, Or.b, 1 - u);
        }, br);
        if (band) Destroy(band.gameObject);
        if (label) Destroy(label.gameObject);
    }

    // ---------- Outils d'affichage ----------

    static Texture2D Tex(string name) => Resources.Load<Texture2D>("BOLT/" + name);

    Texture2D back;
    bool backChecked;
    Texture2D Back
    {
        get
        {
            if (!backChecked)
            {
                backChecked = true;
                back = Tex(DosCarte);
                if (back == null)
                    Debug.LogWarning("BOLT : dos de carte introuvable : Resources/BOLT/" + DosCarte + " (change DosCarte en haut de BoltApp.cs)");
            }
            return back;
        }
    }

    // Si le dos de carte est introuvable, on affiche un carton brun à la place d'un carré blanc
    Color BackTint => Back != null ? Color.white : new Color(0.32f, 0.2f, 0.1f);

    // Carte animée au-dessus du plateau (calque des effets)
    RawImage Flying(Texture texture, Vector2 p, float size, float rot)
    {
        var image = Raw(texture, p.x, p.y, size, size, texture != null ? Color.white : BackTint, fx);
        image.rectTransform.localEulerAngles = new Vector3(0, 0, rot);
        return image;
    }

    static void SetPos(RectTransform r, Vector2 p) => r.anchoredPosition = new Vector2(p.x, -p.y);
    static Vector2 GetPos(RectTransform r) => new Vector2(r.anchoredPosition.x, -r.anchoredPosition.y);

    void Clear()
    {
        targets.Clear();
        handViews.Clear();
        views.Clear();
        hpTexts.Clear();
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

    void ClearFx()
    {
        foreach (Transform child in fx)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    T Node<T>(float x, float y, float width, float height, RectTransform parent = null) where T : Component
    {
        var go = new GameObject("UI", typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent != null ? parent : stage, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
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

    RawImage Picture(string name, float x, float y, float w, float h) => Raw(Tex(name), x, y, w, h, Color.white);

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

    // Bouton : rebondit quand on appuie ; une zone invisible (posée sur une maquette) fait un flash à la place
    void Hotspot(float x, float y, float w, float h, System.Action action, string label = null,
                 Color color = default, RectTransform parent = null)
    {
        var image = Box(x, y, w, h, color, parent); // sans couleur = zone invisible sur la maquette
        image.gameObject.AddComponent<Button>().onClick.AddListener(() => action());
        image.gameObject.AddComponent<Pressable>().invisible = color.a == 0;
        if (label != null)
            Text_(label, x, y, w, h, Mathf.RoundToInt(Mathf.Min(34, h * 0.5f)), Color.white, parent).transform.SetParent(image.transform, true);
    }
}
