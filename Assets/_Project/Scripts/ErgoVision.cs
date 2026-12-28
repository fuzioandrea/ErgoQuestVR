using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

// Ergo Vision (manuale, punto 5; storyboard, punto 3): la scena si scurisce, il manichino diventa grigio
// e sulle sue articolazioni compaiono pallini colorati con l'angolo simulato:
// verde = OK, giallo = Attenzione, rosso = Critico (gli stessi stati della valutazione).
// Sulla mano compare lo stato della tastiera (digitazione) o del mouse (uso del mouse).
// Si accende e spegne dal pannello, o con il tasto V sul PC, solo durante le missioni.
// Va messo su GameManager. I riferimenti lasciati vuoti vengono cercati nella scena.
public class ErgoVision : MonoBehaviour
{
    [Header("Riferimenti (se vuoti, vengono cercati nella scena)")]
    public ErgoEvaluator evaluator;
    public ProfileApplier mannequin;
    public GameFlow flow;
    public PcCameraController pcCamera;
    [Tooltip("La luce principale (Directional Light).")]
    public Light mainLight;

    [Header("Aspetto")]
    [Tooltip("Quanta luce resta nella scena con Ergo Vision accesa (1 = tutta, 0 = buio).")]
    [Range(0f, 1f)] public float sceneLight = 0.35f;
    [Tooltip("Colore del manichino con Ergo Vision accesa.")]
    public Color bodyColor = new Color(0.55f, 0.57f, 0.62f, 1f);
    [Tooltip("Diametro dei pallini (metri).")]
    public float markerSize = 0.07f;
    [Tooltip("Tasto V per accendere e spegnere (prove su PC).")]
    public bool useKey = true;

    public bool IsOn { get { return on; } }

    // Dove va la scritta rispetto al pallino.
    enum Side { Above, Back, Front, Below }

    class Marker
    {
        public string label;
        public HumanBodyBones bone;
        public HumanBodyBones fallback;
        public Side side;
        public Transform root;
        public Image dot;
        public RectTransform textRect;
        public Text text;
        public int placed = -99;   // ultima posizione della scritta (per non rifarla a ogni fotogramma)
        public Vector2 basePos;    // posizione della scritta prima di spostarla per non sovrapporsi
        public float shift;        // spostamento in verticale scelto (unità del pallino)
        public float shown;        // spostamento mostrato: va verso "shift" in modo graduale
        public int dir;            // direzione dell'ultimo spostamento: 1 = su, -1 = giù, 0 = al suo posto
        public bool outward;       // vista da dietro: scritta dal lato in cui sporge dal corpo (gomito)
        public Image line;         // linea dal pallino alla scritta, quando la scritta è lontana
    }

    // Riquadro come si vede dalla camera: x e y divisi per la profondità.
    struct Box
    {
        public float xMin, xMax, yMin, yMax;
        public bool Overlaps(Box o, float margin)
        {
            return xMin < o.xMax + margin && xMax > o.xMin - margin && yMin < o.yMax + margin && yMax > o.yMin - margin;
        }
    }

    // Pallino visibile visto dalla camera, con le misure della sua scritta.
    class Placement
    {
        public Marker marker;
        public float x, y;   // centro del pallino (diviso per la profondità)
        public float k;      // grandezza di un'unità del pallino, vista dalla camera
        public float w, h;   // larghezza e altezza della scritta (unità del pallino)
    }

    readonly List<Placement> placements = new List<Placement>();
    readonly List<Box> taken = new List<Box>();

    // "Mano": stato della tastiera o del mouse, a seconda dell'attività.
    const string HandLabel = "Mano";

    readonly List<Marker> markers = new List<Marker>();
    bool on;
    Animator body;
    Material overlay;
    Sprite circle;
    float savedLight;
    // Le altre luci della stanza (per esempio la lampada): si abbassano insieme alla luce principale.
    readonly List<Light> otherLights = new List<Light>();
    readonly List<float> otherIntensity = new List<float>();
    Material savedSky;
    Material darkSky;
    Color savedAmbientSky, savedAmbientEquator, savedAmbientGround;
    float savedAmbientIntensity;
    bool ambientDimmed;

    void Awake()
    {
        if (evaluator == null) evaluator = FindAnyObjectByType<ErgoEvaluator>();
        if (mannequin == null) mannequin = FindAnyObjectByType<ProfileApplier>();
        if (flow == null) flow = FindAnyObjectByType<GameFlow>();
        if (pcCamera == null) pcCamera = FindAnyObjectByType<PcCameraController>();   // in modalità visore è spenta: resta vuoto
        if (mainLight == null) mainLight = RenderSettings.sun;
        if (mainLight == null)
        {
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { mainLight = l; break; }
        }
        if (evaluator != null) body = evaluator.GetComponent<Animator>();
    }

    void Update()
    {
        bool playing = flow == null || flow.IsPlaying;
        if (on && !playing) SetOn(false);   // fuori dalle missioni (schermate, confronto) resta spenta

        if (useKey && playing)
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.vKey.wasPressedThisFrame) Toggle();
        }
    }

    public void Toggle()
    {
        SetOn(!on);
    }

    public void SetOn(bool value)
    {
        if (value == on) return;
        if (value && (body == null || evaluator == null)) return;
        on = value;

        if (on)
        {
            if (markers.Count == 0) BuildMarkers();
            foreach (Marker m in markers) if (m.root != null) m.root.gameObject.SetActive(true);
            Dim(true);
            TintBody(true);
        }
        else
        {
            foreach (Marker m in markers) if (m.root != null) m.root.gameObject.SetActive(false);
            Dim(false);
            TintBody(false);
        }
    }

    // ---------- Pallini sulle articolazioni ----------

    void BuildMarkers()
    {
        // Materiale dell'interfaccia che si disegna sopra a tutto, così i pallini si vedono anche
        // attraverso il corpo e la scrivania.
        overlay = new Material(Graphic.defaultGraphicMaterial);
        overlay.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
        circle = MakeCircle();

        AddMarker("Sguardo", HumanBodyBones.Head, HumanBodyBones.Head, Side.Above);
        AddMarker("Collo", HumanBodyBones.Neck, HumanBodyBones.Head, Side.Back);
        AddMarker("Spalla", HumanBodyBones.RightUpperArm, HumanBodyBones.RightUpperArm, Side.Front);
        AddMarker("Tronco", HumanBodyBones.Chest, HumanBodyBones.Spine, Side.Back);
        AddMarker("Gomito", HumanBodyBones.RightLowerArm, HumanBodyBones.RightLowerArm, Side.Below, true);
        AddMarker(HandLabel, HumanBodyBones.RightHand, HumanBodyBones.RightHand, Side.Front);
        AddMarker("Anca", HumanBodyBones.RightUpperLeg, HumanBodyBones.Hips, Side.Back);
        AddMarker("Ginocchio", HumanBodyBones.RightLowerLeg, HumanBodyBones.RightLowerLeg, Side.Below);
        AddMarker("Piedi", HumanBodyBones.RightFoot, HumanBodyBones.RightFoot, Side.Front);
    }

    void AddMarker(string label, HumanBodyBones bone, HumanBodyBones fallback, Side side, bool outward = false)
    {
        Marker m = new Marker();
        m.label = label;
        m.bone = bone;
        m.fallback = fallback;
        m.side = side;
        m.outward = outward;

        GameObject go = new GameObject("Ergo Vision " + label, typeof(RectTransform));
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.sortingOrder = 10;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(100f, 100f);
        rt.localScale = Vector3.one * (markerSize / 100f);
        m.root = go.transform;

        // Linea tra il pallino e la scritta (disegnata sotto il pallino), visibile solo quando
        // la scritta è stata spostata lontano per non sovrapporsi alle altre.
        GameObject lineGO = new GameObject("Linea", typeof(RectTransform), typeof(Image));
        lineGO.transform.SetParent(go.transform, false);
        m.line = lineGO.GetComponent<Image>();
        m.line.material = overlay;
        m.line.raycastTarget = false;
        m.line.rectTransform.pivot = new Vector2(0f, 0.5f);
        Outline lineOutline = lineGO.AddComponent<Outline>();
        lineOutline.effectColor = new Color(0f, 0f, 0f, 0.85f);
        lineOutline.effectDistance = new Vector2(3f, -3f);
        m.line.enabled = false;

        // Bordo scuro e pallino colorato
        Image ring = NewImage(go.transform, 124f);
        ring.color = new Color(0f, 0f, 0f, 0.85f);
        m.dot = NewImage(go.transform, 100f);

        // Scritta con il valore
        GameObject textGO = new GameObject("Testo", typeof(RectTransform), typeof(Text));
        textGO.transform.SetParent(go.transform, false);
        m.text = textGO.GetComponent<Text>();
        m.text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        m.text.fontSize = 60;
        m.text.fontStyle = FontStyle.Bold;
        m.text.horizontalOverflow = HorizontalWrapMode.Overflow;
        m.text.verticalOverflow = VerticalWrapMode.Overflow;
        m.text.raycastTarget = false;
        m.text.material = overlay;
        Outline outline = textGO.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.9f);
        outline.effectDistance = new Vector2(3f, -3f);
        m.textRect = m.text.rectTransform;
        m.textRect.sizeDelta = new Vector2(700f, 80f);

        go.SetActive(false);
        markers.Add(m);
    }

    Image NewImage(Transform parent, float size)
    {
        GameObject go = new GameObject("Pallino", typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.sprite = circle;
        img.material = overlay;
        img.raycastTarget = false;
        img.rectTransform.sizeDelta = new Vector2(size, size);
        return img;
    }

    // Cerchio bianco con bordo morbido, colorato poi dall'Image.
    static Sprite MakeCircle()
    {
        const int n = 64;
        Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] px = new Color32[n * n];
        float r = n / 2f - 1f;
        for (int y = 0; y < n; y++)
        {
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - n / 2f;
                float dy = y + 0.5f - n / 2f;
                float a = Mathf.Clamp01(r - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                px[y * n + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, n, n), new Vector2(0.5f, 0.5f), 100f);
    }

    void LateUpdate()
    {
        if (!on || body == null) return;

        Camera cam = pcCamera != null && pcCamera.isActiveAndEnabled ? pcCamera.GetComponent<Camera>() : Camera.main;
        if (cam == null) return;
        Vector3 camPos = cam.transform.position;
        Vector3 camRight = cam.transform.right;
        Vector3 forward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up).normalized;

        // Centro del corpo: serve per capire da che lato sporge il gomito visto da dietro.
        Transform center = body.GetBoneTransform(HumanBodyBones.Chest);
        if (center == null) center = body.GetBoneTransform(HumanBodyBones.Hips);
        float side = Vector3.Dot(camRight, forward);
        bool fromBehind = Mathf.Abs(side) < 0.8f;   // vista da dietro (o da davanti), anche di tre quarti

        foreach (Marker m in markers)
        {
            ErgoEvaluator.ReportLine line;
            bool shown = FindLine(m.label, out line);
            Transform bone = body.GetBoneTransform(m.bone);
            if (bone == null) bone = body.GetBoneTransform(m.fallback);
            if (!shown || bone == null)
            {
                if (m.root.gameObject.activeSelf) m.root.gameObject.SetActive(false);
                continue;
            }
            if (!m.root.gameObject.activeSelf) m.root.gameObject.SetActive(true);

            // Pallino sull'articolazione, parallelo allo schermo (così le scritte non si vedono storte).
            Vector3 p = MarkerPoint(m, bone);
            m.root.position = p + (camPos - p).normalized * 0.05f;
            m.root.rotation = cam.transform.rotation;

            m.dot.color = ErgoEvaluator.StatusColor(line.status);
            m.text.color = ErgoEvaluator.StatusColor(line.status);
            string value = m.label == HandLabel ? HandText(line) : $"{line.label}: {line.measure}";
            // Senza colori lo stato si legge a parole accanto alla misura.
            if (!ErgoEvaluator.ColorsOn) value += " · " + ErgoEvaluator.StateText(line.status);
            if (m.text.text != value) m.text.text = value;

            // Scritta dietro o davanti al corpo (visto dalla camera), sopra o sotto.
            // 1 = a destra, 2 = a sinistra. Visto da dietro (o da davanti) il manichino non ha un
            // "davanti" a destra o a sinistra: le scritte Front vanno a destra e quelle Back a sinistra,
            // così si dividono sui due lati invece di accalcarsi tutte da una parte.
            int place;
            if (m.outward && fromBehind && center != null)
            {
                // Gomito visto da dietro: sotto finirebbe tra mano e ginocchio, quindi la scritta va
                // dal lato in cui il gomito sporge dal corpo. Cambia lato solo se il gomito passa
                // chiaramente dall'altra parte (3 cm), così non salta avanti e indietro.
                float x = Vector3.Dot(p - center.position, camRight);
                if (m.placed == 1 && x > -0.03f) place = 1;
                else if (m.placed == 2 && x < 0.03f) place = 2;
                else place = x >= 0f ? 1 : 2;
            }
            else if (m.side == Side.Above) place = 0;
            else if (m.side == Side.Below) place = 3;
            else if (m.side == Side.Front) place = side >= 0f ? 1 : 2;
            else place = side >= 0f ? 2 : 1;
            if (place != m.placed) PlaceText(m, place);
        }

        SpreadLabels(cam);
    }

    // Punto del pallino: di solito l'articolazione.
    //  - Sguardo: sugli occhi, da dove si misura lo sguardo (Head Look).
    //  - Collo: a metà del collo, verso la testa. La base del collo è all'altezza delle spalle:
    //    vista di lato, il suo pallino finirebbe sopra quello della spalla.
    //  - Tronco: sulla schiena. L'osso del petto è al centro del corpo: vista di lato, con il braccio
    //    lungo il fianco, il suo pallino finirebbe sopra quello del gomito.
    Vector3 MarkerPoint(Marker m, Transform bone)
    {
        if (m.label == "Tronco")
        {
            Vector3 back = -Vector3.ProjectOnPlane(body.transform.forward, Vector3.up).normalized;
            return bone.position + back * (0.1f * body.transform.lossyScale.y);
        }
        if (m.label == "Sguardo" && evaluator != null && evaluator.view != null)
        {
            Vector3 eye = evaluator.view.eyePosition;
            if (eye.sqrMagnitude > 0.0001f) return eye;
        }
        if (m.label == "Collo")
        {
            Transform head = body.GetBoneTransform(HumanBodyBones.Head);
            if (head != null && head != bone) return Vector3.Lerp(bone.position, head.position, 0.7f);
        }
        return bone.position;
    }

    // Se una scritta si sovrappone a un'altra scritta o a un altro pallino, come si vedono dalla camera,
    // la sposta in su o in giù del minimo necessario.
    // Il manichino si muove sempre un po' con l'animazione: per non far saltare le scritte su e giù
    // da un fotogramma all'altro,
    //  - si sistemano sempre nello stesso ordine, dalla testa ai piedi;
    //  - una scritta spostata resta dov'è finché lì non tocca niente, e torna al suo posto solo quando
    //    c'è spazio con un margine in più;
    //  - quando deve spostarsi di nuovo, va nella stessa direzione della volta prima;
    //  - lo spostamento sullo schermo è graduale.
    void SpreadLabels(Camera cam)
    {
        Transform ct = cam.transform;
        placements.Clear();
        foreach (Marker m in markers)   // ordine fisso, dalla testa ai piedi
        {
            if (!m.root.gameObject.activeSelf) continue;
            Vector3 d = m.root.position - ct.position;
            float z = Vector3.Dot(d, ct.forward);
            if (z < 0.05f) continue;
            Placement p = new Placement();
            p.marker = m;
            p.k = m.root.lossyScale.y / z;
            p.x = Vector3.Dot(d, ct.right) / z;
            p.y = Vector3.Dot(d, ct.up) / z;
            p.w = m.text.preferredWidth;
            p.h = m.text.preferredHeight;
            placements.Add(p);
        }

        // Tutti i pallini sono ostacoli: il pallino i appartiene a placements[i].
        taken.Clear();
        foreach (Placement p in placements) taken.Add(DotBox(p));

        float follow = 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.1f);
        foreach (Placement p in placements)
        {
            Marker m = p.marker;
            float margin = 8f * p.k;
            float s;
            if (Free(p, 0f, margin * 2f))
            {
                s = 0f;   // al suo posto c'è spazio, anche con un margine in più
                m.dir = 0;
            }
            else if (m.dir != 0 && Free(p, m.shift, margin))
            {
                s = m.shift;   // dove era non tocca niente: resta lì
            }
            else
            {
                // Una scritta sopra il pallino si sposta solo in su, una sotto solo in giù:
                // così non copre mai il proprio pallino.
                bool locked = m.placed == 0 || m.placed == 3;
                if (m.placed == 0) m.dir = 1;
                else if (m.placed == 3) m.dir = -1;
                s = Search(p, margin, ref m.dir, locked);
            }
            m.shift = s;
            m.shown = Mathf.Lerp(m.shown, s, follow);
            m.textRect.anchoredPosition = m.basePos + new Vector2(0f, m.shown);
            UpdateLine(m, p);
            taken.Add(LabelBox(p, s));
        }
    }

    // Linea dal pallino alla scritta, solo se la scritta è lontana dal pallino (al suo posto è a 70-75 unità).
    void UpdateLine(Marker m, Placement p)
    {
        Vector2 b = m.basePos + new Vector2(0f, m.shown);
        float left, bottom;
        switch (m.placed)
        {
            case 0: left = b.x - p.w / 2f; bottom = b.y; break;   // sopra
            case 3: left = b.x - p.w / 2f; bottom = b.y - p.h; break;   // sotto
            case 1: left = b.x; bottom = b.y - p.h / 2f; break;  // a destra
            default: left = b.x - p.w; bottom = b.y - p.h / 2f; break;  // a sinistra
        }
        // Punto della scritta più vicino al centro del pallino.
        Vector2 near = new Vector2(Mathf.Clamp(0f, left, left + p.w), Mathf.Clamp(0f, bottom, bottom + p.h));
        float dist = near.magnitude;
        bool show = dist > 95f;
        if (m.line.enabled != show) m.line.enabled = show;
        if (!show) return;

        const float start = 62f;   // bordo del pallino
        RectTransform lr = m.line.rectTransform;
        lr.anchoredPosition = near / dist * start;
        lr.sizeDelta = new Vector2(dist - start, 10f);
        lr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(near.y, near.x) * Mathf.Rad2Deg);
        m.line.color = m.dot.color;
    }

    // Vero se la scritta, spostata di s, non tocca i pallini né le scritte già sistemate.
    bool Free(Placement p, float s, float margin)
    {
        Box box = LabelBox(p, s);
        for (int i = 0; i < taken.Count; i++)
        {
            if (i < placements.Count && placements[i] == p) continue;   // il proprio pallino non conta
            if (box.Overlaps(taken[i], margin)) return false;
        }
        return true;
    }

    // Spostamento minimo che libera la scritta: prova sia in su sia in giù fino in fondo e sceglie
    // quello che la lascia più vicina al pallino. dir: direzione della volta prima (1 su, -1 giù, 0 nessuna):
    // si tiene finché l'altra non è molto più corta, così la scritta non salta da una parte all'altra.
    // locked: scritte sopra o sotto il pallino, che possono andare solo nella direzione dir.
    float Search(Placement p, float margin, ref int dir, bool locked)
    {
        float up = SearchDir(p, margin, 1);
        float down = SearchDir(p, margin, -1);
        if (locked) return dir > 0 ? up : down;

        int best = Mathf.Abs(up) <= Mathf.Abs(down) ? 1 : -1;
        if (dir != 0 && best != dir)
        {
            float keep = Mathf.Abs(dir > 0 ? up : down);
            float other = Mathf.Abs(dir > 0 ? down : up);
            if (other > keep * 0.6f) best = dir;   // l'altra direzione non è molto più corta: resta com'era
        }
        dir = best;
        return best > 0 ? up : down;
    }

    // Sposta la scritta in una sola direzione (1 su, -1 giù) finché non tocca più niente.
    float SearchDir(Placement p, float margin, int dir)
    {
        float s = 0f;
        for (int iter = 0; iter < 8; iter++)
        {
            Box box = LabelBox(p, s);
            int hit = -1;
            for (int i = 0; i < taken.Count; i++)
            {
                if (i < placements.Count && placements[i] == p) continue;   // il proprio pallino non conta
                if (box.Overlaps(taken[i], margin)) { hit = i; break; }
            }
            if (hit < 0) break;
            Box o = taken[hit];
            s = dir > 0 ? s + (o.yMax + margin - box.yMin) / p.k : s - (box.yMax - (o.yMin - margin)) / p.k;
        }
        return s;
    }

    // Riquadro della scritta, spostata di s unità in verticale.
    static Box LabelBox(Placement p, float s)
    {
        Vector2 b = p.marker.basePos;
        float left, bottom;
        switch (p.marker.placed)
        {
            case 0: left = b.x - p.w / 2f; bottom = b.y; break;   // sopra
            case 3: left = b.x - p.w / 2f; bottom = b.y - p.h; break;   // sotto
            case 1: left = b.x; bottom = b.y - p.h / 2f; break;  // a destra
            default: left = b.x - p.w; bottom = b.y - p.h / 2f; break;  // a sinistra
        }
        Box box;
        box.xMin = p.x + left * p.k;
        box.xMax = p.x + (left + p.w) * p.k;
        box.yMin = p.y + (bottom + s) * p.k;
        box.yMax = p.y + (bottom + p.h + s) * p.k;
        return box;
    }

    // Riquadro del pallino con il suo bordo scuro (124 unità).
    static Box DotBox(Placement p)
    {
        float r = 62f * p.k;
        Box box;
        box.xMin = p.x - r;
        box.xMax = p.x + r;
        box.yMin = p.y - r;
        box.yMax = p.y + r;
        return box;
    }

    void PlaceText(Marker m, int place)
    {
        m.placed = place;
        RectTransform t = m.textRect;
        t.anchorMin = new Vector2(0.5f, 0.5f);
        t.anchorMax = new Vector2(0.5f, 0.5f);
        switch (place)
        {
            case 0:   // sopra
                t.pivot = new Vector2(0.5f, 0f);
                t.anchoredPosition = new Vector2(0f, 70f);
                m.text.alignment = TextAnchor.LowerCenter;
                break;
            case 3:   // sotto
                t.pivot = new Vector2(0.5f, 1f);
                t.anchoredPosition = new Vector2(0f, -70f);
                m.text.alignment = TextAnchor.UpperCenter;
                break;
            case 1:   // a destra
                t.pivot = new Vector2(0f, 0.5f);
                t.anchoredPosition = new Vector2(75f, 0f);
                m.text.alignment = TextAnchor.MiddleLeft;
                break;
            default:  // a sinistra
                t.pivot = new Vector2(1f, 0.5f);
                t.anchoredPosition = new Vector2(-75f, 0f);
                m.text.alignment = TextAnchor.MiddleRight;
                break;
        }
        m.basePos = t.anchoredPosition;
        m.shift = 0f;
        m.shown = 0f;
        m.dir = 0;
    }

    // Scritta corta sulla mano: "Tastiera: 6 cm sotto i gomiti" oppure "Mouse: zona occasionale".
    static string HandText(ErgoEvaluator.ReportLine line)
    {
        return line.label == "Tastiera" ? $"Tastiera: {line.measure}" : $"Mouse: {line.measure}";
    }

    // Riga della valutazione per il pallino. Per la mano: tastiera nella digitazione,
    // la voce peggiore del mouse nell'uso del mouse; niente nella lettura.
    bool FindLine(string label, out ErgoEvaluator.ReportLine found)
    {
        found = new ErgoEvaluator.ReportLine();
        bool any = false;
        foreach (ErgoEvaluator.ReportLine l in evaluator.Lines)
        {
            if (l.label == null) continue;
            if (label == HandLabel)
            {
                bool handItem = l.label == "Tastiera" || l.label == "Altezza del mouse" ||
                                l.label == "Distanza del mouse" || l.label == "Allineamento del mouse";
                if (handItem && (!any || l.status > found.status))
                {
                    found = l;
                    any = true;
                }
            }
            else if (l.label == label)
            {
                found = l;
                return true;
            }
        }
        return any;
    }

    // ---------- Scena scura e manichino grigio ----------

    void Dim(bool dark)
    {
        if (dark)
        {
            if (mainLight != null)
            {
                savedLight = mainLight.intensity;
                mainLight.intensity = savedLight * sceneLight;
            }
            // Anche le altre luci (lampada e simili) scendono nella stessa misura.
            otherLights.Clear();
            otherIntensity.Clear();
            foreach (Light l in FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l == mainLight) continue;
                otherLights.Add(l);
                otherIntensity.Add(l.intensity);
                l.intensity *= sceneLight;
            }
            // Cielo più scuro: si usa una copia del materiale, così l'originale del progetto non cambia.
            savedSky = RenderSettings.skybox;
            if (savedSky != null && savedSky.HasProperty("_Exposure"))
            {
                darkSky = new Material(savedSky);
                darkSky.SetFloat("_Exposure", savedSky.GetFloat("_Exposure") * sceneLight);
                RenderSettings.skybox = darkSky;
            }
            // Si abbassa anche la luce ambientale, così si scuriscono pure le pareti in ombra.
            savedAmbientSky = RenderSettings.ambientSkyColor;
            savedAmbientEquator = RenderSettings.ambientEquatorColor;
            savedAmbientGround = RenderSettings.ambientGroundColor;
            savedAmbientIntensity = RenderSettings.ambientIntensity;
            RenderSettings.ambientSkyColor = Scale(savedAmbientSky, sceneLight);
            RenderSettings.ambientEquatorColor = Scale(savedAmbientEquator, sceneLight);
            RenderSettings.ambientGroundColor = Scale(savedAmbientGround, sceneLight);
            RenderSettings.ambientIntensity = savedAmbientIntensity * sceneLight;
            ambientDimmed = true;
            DynamicGI.UpdateEnvironment();
        }
        else
        {
            if (mainLight != null) mainLight.intensity = savedLight;
            for (int i = 0; i < otherLights.Count; i++)
                if (otherLights[i] != null) otherLights[i].intensity = otherIntensity[i];
            otherLights.Clear();
            otherIntensity.Clear();
            if (darkSky != null)
            {
                RenderSettings.skybox = savedSky;
                Destroy(darkSky);
                darkSky = null;
            }
            if (ambientDimmed)
            {
                RenderSettings.ambientSkyColor = savedAmbientSky;
                RenderSettings.ambientEquatorColor = savedAmbientEquator;
                RenderSettings.ambientGroundColor = savedAmbientGround;
                RenderSettings.ambientIntensity = savedAmbientIntensity;
                ambientDimmed = false;
                DynamicGI.UpdateEnvironment();
            }
        }
    }

    static Color Scale(Color c, float k)
    {
        return new Color(c.r * k, c.g * k, c.b * k, c.a);
    }

    void TintBody(bool gray)
    {
        if (mannequin == null) return;
        if (!gray)
        {
            mannequin.Apply(mannequin.profile);   // torna il colore del personaggio
            return;
        }
        foreach (Renderer r in mannequin.GetComponentsInChildren<Renderer>())
        {
            Material[] mats = r.materials;
            int i = mannequin.tintMaterialIndex;
            if (i < 0 || i >= mats.Length) continue;
            if (mats[i].HasProperty("_BaseColor")) mats[i].SetColor("_BaseColor", bodyColor);
            else if (mats[i].HasProperty("_Color")) mats[i].SetColor("_Color", bodyColor);
        }
    }

    // Quando si ferma il gioco (o si chiude il programma) Unity distrugge tutti gli oggetti in un ordine
    // qualsiasi: i pallini potrebbero essere già spariti. In quel caso non c'è niente da rimettere a posto,
    // perché la scena torna comunque com'era.
    bool quitting;

    void OnApplicationQuit()
    {
        quitting = true;
    }

    void OnDisable()
    {
        if (on && !quitting) SetOn(false);
    }
}