using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Regolazioni della postazione, salvate per il confronto prima/dopo.
[System.Serializable]
public struct WorkstationSettings
{
    public float chair;          // spostamento della sedia in altezza (metri)
    public float desk;           // spostamento della scrivania in altezza (metri)
    public float keyboardZ;      // posizione della tastiera (metri)
    public float monitorHeight;  // spostamento del monitor in altezza (metri)
    public float monitorDepth;   // spostamento del monitor in profondità (metri)
    public bool footrest;
    public float mouseGap;       // distanza del mouse dalla tastiera (metri)
}

// Confronto prima/dopo (storyboard, punto 7): la postazione di partenza e quella sistemata
// vengono mostrate affiancate, con lo stesso manichino che fa la stessa attività in tutte e due.
// Per farlo si crea una copia della postazione con le regolazioni di partenza; il pannello
// mostra voce per voce la misura di prima e quella di adesso, senza percentuali.
// Va messo su GameManager. I riferimenti lasciati vuoti vengono cercati nella scena.
public class BeforeAfterComparison : MonoBehaviour
{
    // Una riga del confronto, pronta da mostrare.
    public struct Row
    {
        public string text;
        public Color color;
    }

    [Header("Riferimenti (se vuoti, vengono cercati nella scena)")]
    [Tooltip("L'oggetto Workstation: viene copiato per mostrare la postazione di partenza.")]
    public Transform workstation;
    public WorkstationAdjuster workstationAdjuster;
    public DeskAdjuster desk;
    public MonitorAdjuster monitor;
    public FootrestController footrest;
    public MouseAdjuster mouseAdjuster;
    public ErgoEvaluator evaluator;
    public MannequinIK hands;
    public PcCameraController pcCamera;
    [Tooltip("World UI su GameManager. Se vuoto, viene cercato nella scena.")]
    public WorldUI ui;

    [Header("Postazione di partenza")]
    [Tooltip("Dove mettere la copia rispetto alla postazione vera (metri). Dietro: viste di lato, le due postazioni sono affiancate.")]
    public Vector3 offset = new Vector3(0f, 0f, -2.2f);
    [Tooltip("Colore del manichino di prima.")]
    public Color beforeColor = new Color(0.62f, 0.64f, 0.7f, 1f);

    [Header("Vista su PC durante il confronto")]
    public float viewDistance = 3.4f;
    public float viewYaw = -90f;
    public float viewPitch = 12f;

    [Header("Pannello nel visore durante il confronto")]
    [Tooltip("Se attivo, nel visore il pannello si sposta a destra delle due postazioni, così non le copre.")]
    public bool movePanelInVR = true;
    [Tooltip("Distanza del pannello da chi guarda durante il confronto (metri).")]
    public float panelDistance = 1.4f;

    static readonly Color improvedColor = new Color(0.4f, 1f, 0.4f, 1f);
    static readonly Color fineColor = new Color(0.72f, 0.85f, 0.72f, 1f);
    static readonly Color attentionColor = new Color(1f, 0.9f, 0.3f, 1f);
    static readonly Color criticalColor = new Color(1f, 0.45f, 0.4f, 1f);

    GameObject clone;
    ErgoEvaluator cloneEvaluator;
    MannequinIK cloneHands;
    Animator cloneBody;
    Animator originalBody;
    Transform beforeLabel;
    Transform afterLabel;
    bool cameraFocused;
    bool panelMoved;
    readonly List<Row> rows = new List<Row>();
    string summary = "";

    public bool Active { get { return clone != null; } }
    // Righe del confronto per l'attività in corso.
    public List<Row> Rows { get { return rows; } }
    // Riassunto in una riga: quante voci sono migliorate, quante erano già a posto...
    public string Summary { get { return summary; } }

    void Awake()
    {
        if (workstationAdjuster == null) workstationAdjuster = FindAnyObjectByType<WorkstationAdjuster>();
        if (workstation == null && workstationAdjuster != null) workstation = workstationAdjuster.transform;
        if (desk == null) desk = FindAnyObjectByType<DeskAdjuster>();
        if (monitor == null) monitor = FindAnyObjectByType<MonitorAdjuster>();
        if (footrest == null) footrest = FindAnyObjectByType<FootrestController>();
        if (mouseAdjuster == null) mouseAdjuster = FindAnyObjectByType<MouseAdjuster>();
        if (evaluator == null) evaluator = FindAnyObjectByType<ErgoEvaluator>();
        if (hands == null) hands = FindAnyObjectByType<MannequinIK>();
        if (pcCamera == null) pcCamera = FindAnyObjectByType<PcCameraController>();   // in modalità visore è spenta: resta vuoto
        if (ui == null) ui = FindAnyObjectByType<WorldUI>();
        if (hands != null) originalBody = hands.GetComponent<Animator>();
    }

    // Regolazioni attuali della postazione vera.
    public WorkstationSettings CaptureCurrent()
    {
        WorkstationSettings s = new WorkstationSettings();
        if (workstationAdjuster != null)
        {
            s.chair = workstationAdjuster.ChairHeightOffset;
            s.keyboardZ = workstationAdjuster.KeyboardZ;
        }
        if (desk != null) s.desk = desk.DeskHeightOffset;
        if (monitor != null)
        {
            s.monitorHeight = monitor.HeightOffset;
            s.monitorDepth = monitor.DepthOffset;
        }
        if (footrest != null) s.footrest = footrest.IsOn;
        if (mouseAdjuster != null) s.mouseGap = mouseAdjuster.Gap;
        return s;
    }

    static void ApplySettings(WorkstationSettings s, WorkstationAdjuster w, DeskAdjuster d, MonitorAdjuster m, FootrestController f, MouseAdjuster mo)
    {
        if (w != null)
        {
            w.SetChairHeightOffset(s.chair);
            w.SetKeyboardZ(s.keyboardZ);
        }
        if (d != null) d.SetDeskHeightOffset(s.desk);
        if (m != null)
        {
            m.SetHeightOffset(s.monitorHeight);
            m.SetDepthOffset(s.monitorDepth);
        }
        if (f != null && f.IsOn != s.footrest) f.SetOn(s.footrest);
        if (mo != null) mo.SetGap(s.mouseGap);
    }

    // Mostra accanto alla postazione vera una copia con le regolazioni "before".
    public void Begin(WorkstationSettings before)
    {
        End();
        if (workstation == null || evaluator == null || hands == null)
        {
            Debug.LogWarning("BeforeAfterComparison: postazione o manichino non trovati, niente confronto.");
            return;
        }

        // Per un attimo la postazione vera torna alle misure di base, così la copia parte da lì
        // (sedia, scrivania e monitor si regolano a partire dalla loro posizione iniziale).
        WorkstationSettings now = CaptureCurrent();
        WorkstationSettings neutral = now;
        neutral.chair = 0f;
        neutral.desk = 0f;
        neutral.monitorHeight = 0f;
        neutral.monitorDepth = 0f;
        ApplySettings(neutral, workstationAdjuster, desk, monitor, footrest, mouseAdjuster);
        clone = Instantiate(workstation.gameObject, workstation.position + offset, workstation.rotation, workstation.parent);
        clone.name = "Postazione di partenza";
        ApplySettings(now, workstationAdjuster, desk, monitor, footrest, mouseAdjuster);

        // La copia non risponde ai tasti e non disegna riquadri sullo schermo.
        foreach (WorkstationAdjuster c in clone.GetComponentsInChildren<WorkstationAdjuster>(true)) c.useKeys = false;
        foreach (DeskAdjuster c in clone.GetComponentsInChildren<DeskAdjuster>(true)) c.useKeys = false;
        foreach (FootrestController c in clone.GetComponentsInChildren<FootrestController>(true)) c.useKeys = false;
        foreach (AdjustmentPanel c in clone.GetComponentsInChildren<AdjustmentPanel>(true)) c.enabled = false;
        foreach (GeometryReadout c in clone.GetComponentsInChildren<GeometryReadout>(true)) c.enabled = false;
        foreach (AngleCalculator c in clone.GetComponentsInChildren<AngleCalculator>(true)) c.showOnScreen = false;
        foreach (ErgoEvaluator c in clone.GetComponentsInChildren<ErgoEvaluator>(true)) c.showPanel = false;

        // Il manichino copiato tiene statura e posizione, ma non viene ricolorato dal suo profilo.
        ProfileApplier cloneProfile = clone.GetComponentInChildren<ProfileApplier>(true);
        if (cloneProfile != null) cloneProfile.profile = null;

        // Regolazioni di partenza sulla copia.
        ApplySettings(before,
            clone.GetComponentInChildren<WorkstationAdjuster>(true),
            clone.GetComponentInChildren<DeskAdjuster>(true),
            clone.GetComponentInChildren<MonitorAdjuster>(true),
            clone.GetComponentInChildren<FootrestController>(true),
            clone.GetComponentInChildren<MouseAdjuster>(true));

        cloneEvaluator = clone.GetComponentInChildren<ErgoEvaluator>(true);
        cloneHands = clone.GetComponentInChildren<MannequinIK>(true);
        cloneBody = cloneHands != null ? cloneHands.GetComponent<Animator>() : null;
        if (cloneProfile != null) Tint(cloneProfile.gameObject, cloneProfile.tintMaterialIndex);

        beforeLabel = MakeLabel("Prima");
        afterLabel = MakeLabel("Dopo");

        // Su PC la camera inquadra le due postazioni, viste di lato.
        if (pcCamera != null && pcCamera.isActiveAndEnabled)
        {
            Vector3 middle = workstation.position + offset / 2f + Vector3.up * 0.75f;
            Transform hips = originalBody != null ? originalBody.GetBoneTransform(HumanBodyBones.Hips) : null;
            if (hips != null) middle = hips.position + offset / 2f + Vector3.up * 0.1f;
            pcCamera.Focus(middle, viewDistance, viewYaw, viewPitch);
            cameraFocused = true;
        }

        // Nel visore il pannello si sposta di lato, così non copre le due postazioni.
        PlacePanelBeside();

        SyncActivity();
    }

    // Toglie la copia e riporta la camera com'era.
    public void End()
    {
        if (clone != null) Destroy(clone);
        clone = null;
        cloneEvaluator = null;
        cloneHands = null;
        cloneBody = null;
        if (beforeLabel != null) Destroy(beforeLabel.gameObject);
        if (afterLabel != null) Destroy(afterLabel.gameObject);
        beforeLabel = null;
        afterLabel = null;
        if (cameraFocused && pcCamera != null) pcCamera.ClearFocus();
        cameraFocused = false;
        if (panelMoved && ui != null) ui.ResetVrPanel();
        panelMoved = false;
        rows.Clear();
        summary = "";
    }

    // Nel visore mette il pannello a destra delle due postazioni, viste da chi guarda,
    // a panelDistance metri dagli occhi e poco sotto la loro altezza.
    void PlacePanelBeside()
    {
        if (!movePanelInVR || ui == null || !ui.IsVR || clone == null || workstation == null) return;
        Camera cam = Camera.main;
        if (cam == null) return;

        Bounds both = WorldBounds(workstation.gameObject);
        both.Encapsulate(WorldBounds(clone));

        Vector3 eye = cam.transform.position;
        Vector3 forward = both.center - eye;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) return;
        forward.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        // Angolo (verso destra) del punto più a destra delle due postazioni, visto da chi guarda.
        float maxAngle = -90f;
        Vector3 min = both.min;
        Vector3 max = both.max;
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
            Vector3 d = corner - eye;
            float angle = Mathf.Atan2(Vector3.Dot(d, right), Mathf.Max(0.01f, Vector3.Dot(d, forward))) * Mathf.Rad2Deg;
            maxAngle = Mathf.Max(maxAngle, angle);
        }

        // Il bordo sinistro del pannello sta 5° più a destra delle postazioni.
        float distance = Mathf.Max(0.5f, panelDistance);
        float halfWidthAngle = Mathf.Atan2(ui.VrPanelWidth * 0.5f, distance) * Mathf.Rad2Deg;
        float centerAngle = Mathf.Min(maxAngle + 5f + halfWidthAngle, 75f) * Mathf.Deg2Rad;
        Vector3 position = eye + (forward * Mathf.Cos(centerAngle) + right * Mathf.Sin(centerAngle)) * distance;
        position.y = eye.y - 0.15f;

        ui.MoveVrPanel(position);
        panelMoved = true;
    }

    // Ingombro di un oggetto e dei suoi figli; i pezzi molto grandi (pavimento) non contano.
    static Bounds WorldBounds(GameObject root)
    {
        Bounds b = new Bounds(root.transform.position, Vector3.zero);
        bool first = true;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            if (!r.enabled) continue;
            Bounds rb = r.bounds;
            if (rb.size.x > 4f || rb.size.z > 4f) continue;
            if (first) { b = rb; first = false; }
            else b.Encapsulate(rb);
        }
        return b;
    }

    void Update()
    {
        if (clone == null) return;
        SyncActivity();
        BuildRows();
    }

    void LateUpdate()
    {
        if (clone == null) return;
        PlaceLabel(beforeLabel, cloneBody);
        PlaceLabel(afterLabel, originalBody);
    }

    // Il manichino di prima fa la stessa attività di quello vero ("a compito invariato").
    void SyncActivity()
    {
        if (cloneHands != null && hands != null) cloneHands.handMode = hands.handMode;
        if (cloneEvaluator != null)
        {
            cloneEvaluator.evaluateArms = evaluator.evaluateArms;
            cloneEvaluator.evaluateKeyboard = evaluator.evaluateKeyboard;
            cloneEvaluator.evaluateMouse = evaluator.evaluateMouse;
            cloneEvaluator.deskAdjustable = evaluator.deskAdjustable;
        }
    }

    // Una riga per ogni voce valutata: misura di prima, misura di adesso e com'è cambiata.
    void BuildRows()
    {
        rows.Clear();
        if (cloneEvaluator == null) return;

        int improved = 0, fine = 0, open = 0, worse = 0;
        foreach (ErgoEvaluator.ReportLine after in evaluator.Lines)
        {
            if (after.label == null) continue;

            ErgoEvaluator.ReportLine before;
            bool found = Find(cloneEvaluator.Lines, after.label, out before);

            Row row = new Row();
            if (!found)
            {
                row.text = $"{after.label}: ora {after.measure}";
                row.color = ErgoEvaluator.StatusColor(after.status);
                rows.Add(row);
                continue;
            }

            string verdict;
            if (after.status < before.status) { verdict = "migliorato"; row.color = improvedColor; improved++; }
            else if (after.status > before.status) { verdict = "peggiorato"; row.color = criticalColor; worse++; }
            else if (after.status == ErgoEvaluator.Status.Ok) { verdict = "già a posto"; row.color = fineColor; fine++; }
            else if (after.status == ErgoEvaluator.Status.Attention) { verdict = "ancora da tenere d'occhio"; row.color = attentionColor; open++; }
            else { verdict = "ancora critico"; row.color = criticalColor; open++; }

            row.text = $"{after.label}: prima {before.measure}, ora {after.measure} · {verdict}";
            rows.Add(row);
        }

        string text = "";
        if (improved > 0) text = Add(text, improved == 1 ? "1 voce migliorata" : $"{improved} voci migliorate");
        if (fine > 0) text = Add(text, $"{fine} già a posto");
        if (open > 0) text = Add(text, $"{open} ancora da migliorare");
        if (worse > 0) text = Add(text, worse == 1 ? "1 peggiorata" : $"{worse} peggiorate");
        summary = text.Length > 0 ? text + "." : "";
    }

    static string Add(string text, string part)
    {
        return text.Length == 0 ? part : text + ", " + part;
    }

    static bool Find(List<ErgoEvaluator.ReportLine> lines, string label, out ErgoEvaluator.ReportLine found)
    {
        foreach (ErgoEvaluator.ReportLine l in lines)
        {
            if (l.label == label)
            {
                found = l;
                return true;
            }
        }
        found = new ErgoEvaluator.ReportLine();
        return false;
    }

    // Colora di grigio il manichino di prima (stesso materiale che colora il profilo).
    void Tint(GameObject body, int materialIndex)
    {
        foreach (Renderer r in body.GetComponentsInChildren<Renderer>())
        {
            Material[] mats = r.materials;   // copie dei materiali, solo per la postazione di partenza
            if (materialIndex < 0 || materialIndex >= mats.Length) continue;
            Material m = mats[materialIndex];
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", beforeColor);
            else if (m.HasProperty("_Color")) m.SetColor("_Color", beforeColor);
        }
    }

    // Scritta nella scena sopra la testa del manichino ("Prima" o "Dopo").
    Transform MakeLabel(string text)
    {
        GameObject go = new GameObject("Etichetta " + text, typeof(RectTransform));
        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(300f, 80f);
        rt.localScale = Vector3.one * 0.004f;

        GameObject textGO = new GameObject("Testo", typeof(RectTransform), typeof(Text));
        textGO.transform.SetParent(go.transform, false);
        Text t = textGO.GetComponent<Text>();
        t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        t.fontSize = 48;
        t.fontStyle = FontStyle.Bold;
        t.alignment = TextAnchor.MiddleCenter;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.color = Color.white;
        t.text = text;
        RectTransform tr = t.rectTransform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = Vector2.zero;
        tr.offsetMax = Vector2.zero;

        // Contorno scuro per leggerla anche sul cielo chiaro.
        Outline outline = textGO.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
        outline.effectDistance = new Vector2(2f, -2f);
        return go.transform;
    }

    // Tiene la scritta sopra la testa e girata verso chi guarda.
    void PlaceLabel(Transform label, Animator body)
    {
        if (label == null || body == null) return;
        Transform head = body.GetBoneTransform(HumanBodyBones.Head);
        if (head == null) return;
        label.position = head.position + Vector3.up * 0.45f;

        Camera cam = pcCamera != null && pcCamera.isActiveAndEnabled ? pcCamera.GetComponent<Camera>() : Camera.main;
        if (cam == null) return;
        Vector3 dir = label.position - cam.transform.position;
        if (dir.sqrMagnitude > 0.0001f) label.rotation = Quaternion.LookRotation(dir, Vector3.up);
    }
}