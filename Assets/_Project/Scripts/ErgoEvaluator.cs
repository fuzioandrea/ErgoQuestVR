using System.Collections.Generic;
using UnityEngine;

// Valuta gli angoli del manichino rispetto agli intervalli di riferimento (provvisori, dai file del team)
// e prepara a ogni fotogramma le righe della valutazione, con un suggerimento per ogni voce non OK.
// Le voci valutate dipendono dall'attività (le imposta ActivityManager):
//  - Lettura: niente spalla, gomito, tastiera e mouse (le braccia sono a riposo);
//  - Digitazione: tutte le articolazioni e la tastiera rispetto ai gomiti;
//  - Mouse: tutte le articolazioni, il mouse rispetto ai gomiti, la sua zona di raggiungibilità
//    e il suo allineamento con il gomito.
// Le righe le usa ActivityManager per l'esito della verifica; il pannello WorldUI le mostra.
// Gli intervalli e le tolleranze si modificano dall'Inspector, senza toccare il codice.
// Ogni suggerimento indica la regolazione che riporta davvero la voce nell'intervallo, tenendo conto
// delle altre misure: altezza delle mani rispetto ai gomiti, scrivania fissa o regolabile,
// poggiapiedi e fine corsa della tastiera.
public class ErgoEvaluator : MonoBehaviour
{
    public enum Status { Ok, Attention, Critical }

    [System.Serializable]
    public class JointRule
    {
        public string label;
        public float min;
        public float max;
        [Tooltip("Gradi oltre l'intervallo prima che lo stato diventi Critico.")]
        public float tolerance = 10f;
        public bool evaluate = true;
        public string hintHigh;   // suggerimento se il valore è sopra il massimo
        public string hintLow;    // suggerimento se è sotto il minimo
    }

    // Una riga della valutazione, pronta da mostrare.
    public struct ReportLine
    {
        public string label;    // voce valutata (per esempio "Collo"); null per la riga finale dell'obiettivo
        public string measure;  // solo la misura (per esempio "28°"), usata nel confronto prima/dopo
        public string text;
        public Status status;
        public Color color;
    }

    [Header("Riferimenti")]
    public AngleCalculator angles;

    [Header("Obiettivo")]
    [Tooltip("Secondi in cui la postura deve restare senza criticità per considerare l'obiettivo raggiunto.")]
    public float holdSeconds = 2f;
    public bool objectiveReached;

    [Header("Tolleranza")]
    [Tooltip("Moltiplica la tolleranza di ogni articolazione. 1 = valori della lista, 0.5 = la metà.")]
    public float toleranceMultiplier = 1f;

    [Header("Attività (le imposta ActivityManager)")]
    [Tooltip("Valuta spalla e gomito (spento nella lettura, con le braccia a riposo).")]
    public bool evaluateArms = true;
    [Tooltip("Valuta la tastiera rispetto ai gomiti (digitazione).")]
    public bool evaluateKeyboard = true;
    [Tooltip("Valuta altezza, zona di raggiungibilità e allineamento del mouse (uso del mouse).")]
    public bool evaluateMouse = false;

    [Header("Appoggio dei piedi")]
    [Tooltip("Il manichino (componente Mannequin IK) da cui leggere se i piedi sono appoggiati.")]
    public MannequinIK feet;
    [Tooltip("Centimetri dalla superficie oltre i quali i piedi sono considerati sospesi.")]
    public float footGapToleranceCm = 2f;
    public string feetHint = "Piedi non appoggiati: abbassa la sedia.";
    [Tooltip("Centimetri sotto la seduta adatta alle gambe oltre i quali la sedia è troppo bassa (le ginocchia salgono).")]
    public float lowSeatToleranceCm = 5f;
    public string lowSeatHint = "Sedia troppo bassa per queste gambe: le ginocchia salgono, alzala.";
    [Tooltip("Poggiapiedi (componente su Workstation): se collegato, i suggerimenti ne tengono conto.")]
    public FootrestController footrest;

    [Header("Tastiera e mouse rispetto ai gomiti (valori provvisori)")]
    [Tooltip("La tastiera (Keyboard): la sua superficie viene confrontata con l'altezza dei gomiti a braccia rilassate.")]
    public Transform keyboard;
    [Tooltip("Centimetri massimi della tastiera (o del mouse) sotto i gomiti.")]
    public float keyboardBelowElbowMaxCm = 6f;
    [Tooltip("Centimetri massimi della tastiera (o del mouse) sopra i gomiti.")]
    public float keyboardAboveElbowMaxCm = 2f;
    [Tooltip("Centimetri oltre l'intervallo prima che diventi Critico.")]
    public float keyboardElbowToleranceCm = 3f;
    [Tooltip("Impostato da GameFlow: se falso, i suggerimenti non propongono di regolare la scrivania.")]
    public bool deskAdjustable = true;

    [Header("Mouse (valori provvisori)")]
    [Tooltip("Il mouse sulla scrivania (Mouse). Se vuoto, si usa quello indicato nel componente Mannequin IK.")]
    public Transform mouse;
    [Tooltip("Visto dall'alto: angolo tra il davanti del corpo e la direzione dalla spalla alla mano sul mouse. Fino a qui il mouse è allineato al gomito (OK).")]
    public float mouseSideOkDeg = 30f;
    [Tooltip("Oltre questo angolo il mouse è troppo di lato (Critico); in mezzo è Attenzione.")]
    public float mouseSideMaxDeg = 45f;

    [Header("Monitor (valori della guida del team, provvisori)")]
    [Tooltip("Il manichino (componente Head Look) da cui leggere sguardo e distanza.")]
    public HeadLook view;
    [Tooltip("Sguardo verso il basso accettato (gradi): da ... a ...")]
    public float gazeMinDeg = 0f;
    public float gazeMaxDeg = 20f;
    [Tooltip("Gradi oltre l'intervallo prima che lo sguardo diventi Critico.")]
    public float gazeToleranceDeg = 5f;
    [Tooltip("Distanza occhi-schermo accettata (cm): da ... a ...")]
    public float distanceMinCm = 50f;
    public float distanceMaxCm = 70f;
    [Tooltip("Centimetri oltre l'intervallo prima che la distanza diventi Critica.")]
    public float distanceToleranceCm = 5f;

    [Header("Visualizzazione")]
    [Tooltip("Riquadro del PC (vecchia interfaccia). Lo accende e spegne GameFlow.")]
    public bool showPanel = true;

    [Header("Regole (Collo, Tronco, Spalla, Gomito, Anca, Ginocchio, Caviglia)")]
    public JointRule[] rules;

    static readonly Color okColor = new Color(0.4f, 1f, 0.4f);
    static readonly Color attentionColor = new Color(1f, 0.9f, 0.3f);
    static readonly Color criticalColor = new Color(1f, 0.45f, 0.4f);

    // Colori della valutazione inclusi o esclusi (pulsante nella schermata iniziale, valore di partenza
    // in WorldUI). Esclusi, tutte le voci hanno lo stesso colore neutro e lo stato resta scritto a parole
    // (OK, Attenzione, Critico). Vale per tutto il gioco: pannello, Ergo Vision e confronto prima/dopo.
    public static bool ColorsOn = true;
    static readonly Color neutralColor = new Color(0.92f, 0.93f, 0.95f);
    static readonly string[] zoneNames = { "ottimale", "secondaria", "occasionale" };

    float goodTimer;
    float feetGapCm;
    float seatErrorCm;
    bool feetSupported = true;
    bool seatTooLow;
    Status gazeStatus = Status.Ok;
    Status distanceStatus = Status.Ok;
    Status elbowHeightStatus = Status.Ok;
    float keyboardVsElbowCm;
    bool deskMeasured;        // altezza della tastiera rispetto ai gomiti nota (serve ai suggerimenti su sedia e poggiapiedi)
    bool mouseMeasured;
    Status mouseHeightStatus = Status.Ok;
    float mouseVsElbowCm;
    Status reachStatus = Status.Ok;
    int reachZone;            // 0 ottimale, 1 secondaria, 2 occasionale
    float mouseReachCm;       // distanza in orizzontale dalla spalla destra al polso sul mouse
    float optimalReachCm;     // limite della zona ottimale per questo manichino
    float mouseForwardCm;     // parte di quella distanza in avanti
    float mouseGapCm;         // spazio tra tastiera e mouse
    Status sideStatus = Status.Ok;
    float mouseSideDeg;       // quanto il braccio va di lato per arrivare al mouse
    Animator bodyAnimator;
    WorkstationAdjuster adjuster;   // per sapere se la tastiera è a fine corsa
    bool adjusterSearched;
    Status[] statuses;
    GUIStyle style;
    readonly List<ReportLine> lines = new List<ReportLine>();

    // Righe della valutazione aggiornate a ogni fotogramma (l'ultima è "Postura adeguata!" o "Obiettivo non ancora raggiunto").
    public List<ReportLine> Lines { get { return lines; } }

    // Reset viene chiamato da Unity quando aggiungi il componente: riempie i valori di partenza.
    void Reset()
    {
        rules = new JointRule[]
        {
            new JointRule { label = "Collo",     min = 0,  max = 20,  hintHigh = "Testa troppo china: alza il monitor.",          hintLow = "Testa troppo indietro: abbassa il monitor." },
            new JointRule { label = "Tronco",    min = 90, max = 110, hintHigh = "Schiena troppo reclinata: raddrizza lo schienale.", hintLow = "Schiena troppo in avanti: appoggia la schiena." },
            new JointRule { label = "Spalla",    min = 0,  max = 30,  hintHigh = "Braccio troppo in avanti: avvicina la tastiera.",  hintLow = "" },
            new JointRule { label = "Gomito",    min = 90, max = 110, hintHigh = "Gomito troppo aperto: alza la scrivania o avvicina la tastiera.", hintLow = "Gomito troppo chiuso: abbassa la scrivania." },
            new JointRule { label = "Anca",      min = 90, max = 110, hintHigh = "Sedia troppo alta o seduta inclinata.",          hintLow = "Sedia troppo bassa." },
            new JointRule { label = "Ginocchio", min = 90, max = 110, hintHigh = "Sedia troppo alta: i piedi faticano ad appoggiare.", hintLow = "Sedia troppo bassa: le ginocchia sono molto piegate." },
            // La caviglia è disattivata: la misura va ancora corretta con un marker sul tallone.
            new JointRule { label = "Caviglia",  min = 80, max = 100, evaluate = false }
        };
    }

    // Azzera l'obiettivo (per esempio quando arriva un nuovo manichino o cambia attività).
    public void ResetObjective()
    {
        goodTimer = 0f;
        objectiveReached = false;
    }

    // Il mouse da valutare: quello indicato qui o, se vuoto, quello del componente Mannequin IK.
    Transform MouseObject
    {
        get
        {
            if (mouse != null) return mouse;
            return feet != null ? feet.mouse : null;
        }
    }

    float GetValue(int i)
    {
        switch (i)
        {
            case 0: return angles.neck;
            case 1: return angles.trunk;
            case 2: return angles.shoulder;
            case 3: return angles.elbow;
            case 4: return angles.hip;
            case 5: return angles.knee;
            default: return angles.ankle;
        }
    }

    // Spalla (2) e gomito (3) si valutano solo se le braccia lavorano.
    bool JointActive(int i)
    {
        if (!rules[i].evaluate) return false;
        return evaluateArms || (i != 2 && i != 3);
    }

    // Distanza in gradi dall'intervallo: 0 se il valore è dentro.
    static float Distance(JointRule r, float v)
    {
        if (v < r.min) return r.min - v;
        if (v > r.max) return v - r.max;
        return 0f;
    }

    // Stato di un valore rispetto a un intervallo, con margine e tolleranza.
    static Status Classify(float value, float min, float max, float margin, float tolerance)
    {
        float d = value < min ? min - value : (value > max ? value - max : 0f);
        if (d <= margin) return Status.Ok;
        if (d <= tolerance) return Status.Attention;
        return Status.Critical;
    }

    // Ossa del braccio destro; null se lo scheletro non è disponibile.
    Transform Bone(HumanBodyBones b)
    {
        if (bodyAnimator == null) bodyAnimator = GetComponent<Animator>();
        return bodyAnimator != null ? bodyAnimator.GetBoneTransform(b) : null;
    }

    // Misure di un oggetto dalla sua forma se ha un Renderer, altrimenti dalla scala.
    static float TopY(Transform t)
    {
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.max.y : t.position.y + t.lossyScale.y / 2f;
    }

    static float LeftX(Transform t)
    {
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.min.x : t.position.x - t.lossyScale.x / 2f;
    }

    static float RightX(Transform t)
    {
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.max.x : t.position.x + t.lossyScale.x / 2f;
    }

    // Superficie di un oggetto rispetto al gomito a braccio rilassato (cm, positivo = sopra il gomito).
    static float VersusElbowCm(Transform item, Transform shoulder, Transform elbow)
    {
        float relaxedElbow = shoulder.position.y - Vector3.Distance(shoulder.position, elbow.position);
        return (TopY(item) - relaxedElbow) * 100f;
    }

    // Punto in cui il polso destro appoggia per usare il mouse (lo stesso usato per muovere la mano).
    Vector3 MouseHandPoint(Transform m)
    {
        if (feet != null && feet.mouse == m) return feet.MouseHandTarget();
        Vector3 p = m.position;
        p.y = TopY(m);
        return p;
    }

    void Update()
    {
        if (angles == null || rules == null) return;
        if (statuses == null || statuses.Length != rules.Length) statuses = new Status[rules.Length];

        bool anyCritical = false;
        for (int i = 0; i < rules.Length; i++)
        {
            if (!JointActive(i)) { statuses[i] = Status.Ok; continue; }

            float d = Distance(rules[i], GetValue(i));
            if (d <= 2f) statuses[i] = Status.Ok;   // margine di 2 gradi per non segnalare scarti minimi
            else if (d <= rules[i].tolerance * toleranceMultiplier) statuses[i] = Status.Attention;
            else { statuses[i] = Status.Critical; anyCritical = true; }
        }

        // Regola del manuale: con i piedi sospesi la postura non è mai adeguata, anche se gli angoli sono nei limiti.
        // Seduta troppo bassa rispetto alle gambe: le ginocchia salgono sopra le anche.
        if (feet != null)
        {
            feetGapCm = feet.MaxFootGap * 100f;
            seatErrorCm = feet.SeatHeightError * 100f;
            feetSupported = feetGapCm <= footGapToleranceCm;
            seatTooLow = seatErrorCm < -lowSeatToleranceCm;
            if (!feetSupported || seatTooLow) anyCritical = true;
        }
        else
        {
            feetSupported = true;
            seatTooLow = false;
        }

        Transform sh = Bone(HumanBodyBones.RightUpperArm);   // spalla
        Transform el = Bone(HumanBodyBones.RightLowerArm);   // gomito
        Transform wr = Bone(HumanBodyBones.RightHand);       // polso
        bool arm = sh != null && el != null && wr != null;

        // Tastiera rispetto ai gomiti: si misura sempre (serve ai suggerimenti su sedia e poggiapiedi),
        // ma si valuta solo nella digitazione.
        elbowHeightStatus = Status.Ok;
        deskMeasured = keyboard != null && arm;
        if (deskMeasured) keyboardVsElbowCm = VersusElbowCm(keyboard, sh, el);
        if (evaluateKeyboard && deskMeasured)
        {
            elbowHeightStatus = Classify(keyboardVsElbowCm, -keyboardBelowElbowMaxCm, keyboardAboveElbowMaxCm, 0f, keyboardElbowToleranceCm);
            if (elbowHeightStatus == Status.Critical) anyCritical = true;
        }

        // Mouse (uso del mouse): altezza rispetto ai gomiti, zona di raggiungibilità e allineamento.
        mouseMeasured = false;
        mouseHeightStatus = Status.Ok;
        reachStatus = Status.Ok;
        sideStatus = Status.Ok;
        Transform m = MouseObject;
        if (evaluateMouse && m != null && arm)
        {
            mouseMeasured = true;
            mouseVsElbowCm = VersusElbowCm(m, sh, el);
            mouseHeightStatus = Classify(mouseVsElbowCm, -keyboardBelowElbowMaxCm, keyboardAboveElbowMaxCm, 0f, keyboardElbowToleranceCm);

            // Zone di raggiungibilità relative al corpo (manuale del team, §8): non cerchi di raggio fisso
            // uguali per tutti, ma limiti presi dal braccio destro di questo manichino.
            //  - ottimale: la mano arriva al mouse tenendo il braccio vicino al corpo (non oltre il limite
            //    della regola della spalla, 30°) e allungando l'avambraccio;
            //  - secondaria: per arrivarci il braccio si allontana dal tronco, ma senza essere del tutto teso;
            //  - occasionale: nemmeno il braccio teso arriva, bisognerebbe piegare il busto in avanti.
            float upper = Vector3.Distance(sh.position, el.position);
            float fore = Vector3.Distance(el.position, wr.position);
            float shoulderLimit = rules.Length > 2 ? rules[2].max : 30f;
            optimalReachCm = (upper * Mathf.Sin(shoulderLimit * Mathf.Deg2Rad) + fore) * 100f;

            Vector3 toHand = MouseHandPoint(m) - sh.position;
            Vector3 flat = Vector3.ProjectOnPlane(toHand, Vector3.up);
            mouseReachCm = flat.magnitude * 100f;

            if (toHand.magnitude > upper + fore) reachZone = 2;
            else if (mouseReachCm > optimalReachCm) reachZone = 1;
            else reachZone = 0;
            reachStatus = reachZone == 0 ? Status.Ok : (reachZone == 1 ? Status.Attention : Status.Critical);

            // Allineamento (manuale illustrato: mouse vicino alla tastiera e allineato al gomito).
            // Visto dall'alto, la direzione dalla spalla alla mano dovrebbe andare quasi dritta in avanti:
            // se il mouse è molto di lato, mano e gomito si allontanano dal tronco.
            Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float side = Mathf.Abs(Vector3.Dot(flat, right));
            float ahead = Vector3.Dot(flat, forward);
            mouseForwardCm = ahead * 100f;
            mouseSideDeg = Mathf.Atan2(side, Mathf.Max(ahead, 0.01f)) * Mathf.Rad2Deg;
            sideStatus = Classify(mouseSideDeg, 0f, mouseSideOkDeg, 0f, mouseSideMaxDeg - mouseSideOkDeg);

            mouseGapCm = keyboard != null ? (LeftX(m) - RightX(keyboard)) * 100f : 0f;

            if (mouseHeightStatus == Status.Critical || reachStatus == Status.Critical || sideStatus == Status.Critical)
                anyCritical = true;
        }

        // Monitor: inclinazione dello sguardo e distanza occhi-schermo.
        if (view != null)
        {
            gazeStatus = Classify(view.gazeDownDeg, gazeMinDeg, gazeMaxDeg, 2f, gazeToleranceDeg);
            distanceStatus = Classify(view.eyeToScreenCm, distanceMinCm, distanceMaxCm, 2f, distanceToleranceCm);
            if (gazeStatus == Status.Critical || distanceStatus == Status.Critical) anyCritical = true;
        }

        goodTimer = anyCritical ? 0f : goodTimer + Time.deltaTime;
        objectiveReached = goodTimer >= holdSeconds;

        BuildLines();
    }

    // ---------- Suggerimenti ----------

    bool FootOn { get { return footrest != null && footrest.IsOn; } }

    // Prima lettera maiuscola e punto finale.
    static string Sentence(string fragment)
    {
        if (string.IsNullOrEmpty(fragment)) return "";
        return char.ToUpper(fragment[0]) + fragment.Substring(1) + ".";
    }

    // Mani troppo alte rispetto ai gomiti: la sedia deve salire (o la scrivania scendere).
    string ChairUp()
    {
        if (deskAdjustable) return "alza la sedia o abbassa la scrivania";
        return FootOn ? "alza la sedia" : "alza la sedia; se i piedi non arrivano, poggiapiedi";
    }

    // Mani troppo basse rispetto ai gomiti: la sedia deve scendere di circa lowerCm (o la scrivania salire).
    // Se scendendo la seduta diventerebbe troppo bassa per le gambe e il poggiapiedi è attivo, va tolto.
    string ChairDown(float lowerCm)
    {
        if (deskAdjustable) return "abbassa la sedia o alza la scrivania";
        bool seatWouldBeLow = feet != null && seatErrorCm - lowerCm < -lowSeatToleranceCm;
        return FootOn && seatWouldBeLow ? "togli il poggiapiedi e abbassa la sedia" : "abbassa la sedia";
    }

    // Suggerimento per tastiera o mouse in base alla loro altezza rispetto ai gomiti.
    string HeightHint(float v, Status st)
    {
        if (st == Status.Ok) return "";
        if (v > keyboardAboveElbowMaxCm) return Sentence(ChairUp());
        return Sentence(ChairDown(-keyboardBelowElbowMaxCm - v));
    }

    // Vero se la tastiera può ancora allontanarsi dal bordo (farther) o avvicinarsi.
    bool KeyboardCanMove(bool farther)
    {
        if (!adjusterSearched)
        {
            adjuster = GetComponentInParent<WorkstationAdjuster>();
            adjusterSearched = true;
        }
        if (adjuster == null) return true;
        float z = adjuster.KeyboardZ;
        return farther ? z < adjuster.keyboardMaxZ - 0.005f : z > adjuster.keyboardMinZ + 0.005f;
    }

    // Suggerimenti su piedi e seduta che tengono conto della tastiera: con la scrivania fissa la sedia
    // non può scendere o salire se poi le mani restano troppo alte o troppo basse rispetto ai gomiti.
    // È qui che si vede a chi serve il poggiapiedi (chi ha le gambe corte) e a chi no (chi le ha lunghe).
    string FeetHint()
    {
        bool footOn = footrest != null && footrest.IsOn;
        if (!feetSupported)
        {
            // Abbassando la sedia finché i piedi toccano, la tastiera salirebbe di altrettanto rispetto ai gomiti.
            bool lowerOk = !deskMeasured || deskAdjustable || keyboardVsElbowCm + feetGapCm <= keyboardAboveElbowMaxCm;
            if (footrest == null) return feetHint;
            if (footOn) return "Piedi non appoggiati: abbassa la sedia.";
            return lowerOk
                ? "Piedi non appoggiati: abbassa la sedia."
                : "Piedi non appoggiati: usa il poggiapiedi (abbassando la sedia, la tastiera resterebbe troppo alta).";
        }

        // Seduta troppo bassa per le gambe: alzandola quanto basta, la tastiera scenderebbe rispetto ai gomiti.
        float raise = -seatErrorCm - lowSeatToleranceCm;
        bool raiseOk = !deskMeasured || deskAdjustable || keyboardVsElbowCm - raise >= -keyboardBelowElbowMaxCm;
        if (footOn)
        {
            return raiseOk
                ? "Sedia troppo bassa per queste gambe: alzala o togli il poggiapiedi."
                : "Con il poggiapiedi la seduta resta bassa per queste gambe: togli il poggiapiedi.";
        }
        return lowSeatHint;
    }

    static string HeightText(float v)
    {
        return v >= 0f ? $"{v:F0} cm sopra i gomiti" : $"{-v:F0} cm sotto i gomiti";
    }

    // Suggerimento quando il mouse è fuori dalla zona ottimale.
    string ReachHint()
    {
        bool mouseFar = mouseGapCm > 5f;                     // il mouse è staccato dalla tastiera
        bool keyboardFar = mouseForwardCm > optimalReachCm;  // anche con il mouse accanto alla tastiera sarebbe troppo avanti
        if (mouseFar && keyboardFar) return "Avvicina il mouse alla tastiera e la tastiera al bordo.";
        if (keyboardFar) return "Avvicina la tastiera al bordo: il mouse la segue.";
        return "Avvicina il mouse alla tastiera.";
    }

    // Suggerimento per un'articolazione fuori dall'intervallo.
    // Indici delle regole: 0 collo, 1 tronco, 2 spalla, 3 gomito, 4 anca, 5 ginocchio, 6 caviglia.
    string JointHint(int i, float v)
    {
        bool high = v > rules[i].max;
        switch (i)
        {
            case 0: return high ? NeckHint() : rules[i].hintLow;
            case 2: return high ? ShoulderHint() : rules[i].hintLow;
            case 3: return ElbowHint(high);
            case 4: return high ? SeatHighHint("") : SeatLowHint("le ginocchia salgono");
            case 5: return high ? SeatHighHint("i piedi faticano ad appoggiare") : SeatLowHint("le ginocchia sono molto piegate");
            default: return high ? rules[i].hintHigh : rules[i].hintLow;
        }
    }

    // Collo: la testa segue lo sguardo verso lo schermo. Con lo sguardo verso l'alto si piega indietro.
    string NeckHint()
    {
        if (view != null && view.gazeDownDeg < 0f) return "Testa piegata indietro: abbassa il monitor.";
        return "Testa troppo china: alza il monitor.";
    }

    // Spalla: il braccio va in avanti quando tastiera o mouse sono lontani dal corpo.
    // Se il gomito è già vicino al suo minimo, avvicinando troppo la tastiera si chiuderebbe:
    // allora il suggerimento dice di spostarla solo un po'.
    string ShoulderHint()
    {
        if (mouseMeasured && reachStatus != Status.Ok) return "Braccio teso verso il mouse. " + ReachHint();
        bool elbowTight = rules.Length > 3 && JointActive(3) && angles.elbow < rules[3].min + 5f;
        string amount = elbowTight ? "un po' " : "";
        return mouseMeasured
            ? $"Braccio troppo in avanti: avvicina {amount}la tastiera al bordo, il mouse la segue."
            : $"Braccio troppo in avanti: avvicina {amount}la tastiera al bordo.";
    }

    // Gomito: l'angolo dipende dalla distanza tra spalla e polso.
    //  - Troppo chiuso: la mano è troppo vicina alla spalla. Se le mani sono più alte dei gomiti oltre
    //    il limite, va alzata la sedia (o abbassata la scrivania); se no la tastiera è troppo vicina
    //    al corpo e basta allontanarla un po' (il mouse la segue).
    //  - Troppo aperto: la mano è troppo lontana. Se il mouse è fuori dalla zona ottimale va avvicinato;
    //    se le mani sono molto sotto i gomiti, va abbassata la sedia (o alzata la scrivania);
    //    se no vanno avvicinati il mouse alla tastiera o la tastiera al bordo.
    // Se la tastiera è già a fine corsa, si propone la sedia.
    string ElbowHint(bool open)
    {
        bool mouseTask = mouseMeasured;
        bool measured = mouseTask || deskMeasured;
        float vsElbow = mouseTask ? mouseVsElbowCm : keyboardVsElbowCm;
        string follow = mouseTask ? ", il mouse la segue" : "";

        if (!open)
        {
            bool handsHigh = measured && vsElbow > keyboardAboveElbowMaxCm;
            if (handsHigh) return "Gomito troppo chiuso: le mani sono alte, " + ChairUp() + ".";
            if (KeyboardCanMove(true)) return "Gomito troppo chiuso: allontana un po' la tastiera dal bordo" + follow + ".";
            return "Gomito troppo chiuso: " + ChairUp() + ".";
        }

        if (mouseTask && reachStatus != Status.Ok) return "Braccio teso verso il mouse. " + ReachHint();
        bool handsLow = measured && vsElbow < -keyboardBelowElbowMaxCm;
        if (handsLow) return "Gomito troppo aperto: le mani sono basse, " + ChairDown(-keyboardBelowElbowMaxCm - vsElbow) + ".";
        if (mouseTask && mouseGapCm > 5f) return "Gomito troppo aperto: avvicina il mouse alla tastiera.";
        if (KeyboardCanMove(false)) return "Gomito troppo aperto: avvicina la tastiera al bordo" + follow + ".";
        return "Gomito troppo aperto: " + ChairDown(2f) + ".";
    }

    // Anca o ginocchio troppo chiusi: le ginocchia salgono perché la seduta è bassa per le gambe
    // (o il poggiapiedi alza troppo i piedi). Con la scrivania fissa, se alzando la sedia la tastiera
    // finirebbe troppo sotto i gomiti, va tolto il poggiapiedi.
    string SeatLowHint(string reason)
    {
        string action = "alza la sedia";
        if (FootOn)
        {
            float raise = Mathf.Max(2f, -seatErrorCm);
            bool raiseOk = !deskMeasured || deskAdjustable || keyboardVsElbowCm - raise >= -keyboardBelowElbowMaxCm;
            action = raiseOk ? "alza la sedia o togli il poggiapiedi" : "togli il poggiapiedi";
        }
        return $"Sedia troppo bassa: {reason}, {action}.";
    }

    // Anca o ginocchio troppo aperti: la seduta è alta per le gambe. Con la scrivania fissa, se abbassando
    // la sedia la tastiera finirebbe troppo sopra i gomiti, serve il poggiapiedi.
    string SeatHighHint(string reason)
    {
        float lower = Mathf.Max(2f, seatErrorCm);
        bool lowerOk = !deskMeasured || deskAdjustable || keyboardVsElbowCm + lower <= keyboardAboveElbowMaxCm;
        string action = !lowerOk && footrest != null && !FootOn ? "usa il poggiapiedi" : "abbassa la sedia";
        return reason.Length > 0 ? $"Sedia troppo alta: {reason}, {action}." : $"Sedia troppo alta: {action}.";
    }

    // Mouse troppo di lato: va avvicinato alla tastiera; se è già accanto, la tastiera è troppo vicina
    // al corpo e la mano deve andare di lato per arrivarci: allontanandola, il mouse la segue.
    string SideHint()
    {
        if (mouseGapCm > 2f || !KeyboardCanMove(true)) return "Avvicina il mouse alla tastiera.";
        return "Allontana un po' la tastiera dal bordo: il mouse la segue.";
    }

    // Prepara il testo e lo stato di ogni riga della valutazione.
    void BuildLines()
    {
        lines.Clear();

        for (int i = 0; i < rules.Length; i++)
        {
            if (!JointActive(i)) continue;

            float v = GetValue(i);
            string hint = statuses[i] == Status.Ok ? "" : JointHint(i, v);
            AddLine(rules[i].label, $"{v:F0}°", $"{rules[i].label} {v:F0}°  {StateText(statuses[i])}  {hint}", statuses[i]);
        }

        if (feet != null)
        {
            if (!feetSupported)
                AddLine("Piedi", $"sospesi di {feetGapCm:F0} cm", $"Piedi sospesi di {feetGapCm:F0} cm  Critico  {FeetHint()}", Status.Critical);
            else if (seatTooLow)
                AddLine("Piedi", $"sedia bassa di {-seatErrorCm:F0} cm", $"Sedia bassa di {-seatErrorCm:F0} cm  Critico  {FeetHint()}", Status.Critical);
            else
                AddLine("Piedi", "appoggiati", "Piedi appoggiati, seduta adatta  OK", Status.Ok);
        }

        if (evaluateKeyboard && keyboard != null)
        {
            AddLine("Tastiera", HeightText(keyboardVsElbowCm), $"Tastiera {HeightText(keyboardVsElbowCm)}  {StateText(elbowHeightStatus)}  {HeightHint(keyboardVsElbowCm, elbowHeightStatus)}", elbowHeightStatus);
        }

        if (mouseMeasured)
        {
            AddLine("Altezza del mouse", HeightText(mouseVsElbowCm), $"Mouse {HeightText(mouseVsElbowCm)}  {StateText(mouseHeightStatus)}  {HeightHint(mouseVsElbowCm, mouseHeightStatus)}", mouseHeightStatus);

            string rHint = reachStatus == Status.Ok ? "" : ReachHint();
            AddLine("Distanza del mouse", $"zona {zoneNames[reachZone]}", $"Mouse in zona {zoneNames[reachZone]}: mano a {mouseReachCm:F0} cm dalla spalla (ottimale fino a {optimalReachCm:F0})  {StateText(reachStatus)}  {rHint}", reachStatus);

            if (sideStatus == Status.Ok)
                AddLine("Allineamento del mouse", $"{mouseSideDeg:F0}° di lato", $"Mouse allineato al gomito ({mouseSideDeg:F0}°)  OK", Status.Ok);
            else
                AddLine("Allineamento del mouse", $"{mouseSideDeg:F0}° di lato", $"Mouse troppo di lato ({mouseSideDeg:F0}° rispetto al gomito)  {StateText(sideStatus)}  {SideHint()}", sideStatus);
        }

        if (view != null)
        {
            float g = view.gazeDownDeg;
            string dir = Mathf.Abs(g) < 0.5f ? "orizzontale" : (g > 0f ? $"{g:F0}° verso il basso" : $"{-g:F0}° verso l'alto");
            string gHint = gazeStatus == Status.Ok ? "" : (g > gazeMaxDeg ? "Monitor troppo basso: alzalo." : "Monitor troppo alto: abbassalo.");
            AddLine("Sguardo", dir, $"Sguardo al monitor {dir}  {StateText(gazeStatus)}  {gHint}", gazeStatus);

            float dist = view.eyeToScreenCm;
            string dHint = distanceStatus == Status.Ok ? "" : (dist < distanceMinCm ? "Monitor troppo vicino: allontanalo." : "Monitor troppo lontano: avvicinalo.");
            AddLine("Distanza dal monitor", $"{dist:F0} cm", $"Distanza occhi-monitor {dist:F0} cm  {StateText(distanceStatus)}  {dHint}", distanceStatus);
        }

        ReportLine banner = new ReportLine();
        banner.label = null;
        banner.measure = "";
        banner.text = objectiveReached ? "Postura adeguata!" : "Obiettivo non ancora raggiunto";
        banner.status = objectiveReached ? Status.Ok : Status.Attention;
        banner.color = objectiveReached ? StatusColor(Status.Ok) : Color.white;
        lines.Add(banner);
    }

    void AddLine(string label, string measure, string text, Status st)
    {
        ReportLine line = new ReportLine();
        line.label = label;
        line.measure = measure;
        line.text = text;
        line.status = st;
        line.color = StatusColor(st);
        lines.Add(line);
    }

    public static Color StatusColor(Status st)
    {
        if (!ColorsOn) return neutralColor;
        switch (st)
        {
            case Status.Ok: return okColor;
            case Status.Attention: return attentionColor;
            default: return criticalColor;
        }
    }

    public static string StateText(Status st)
    {
        switch (st)
        {
            case Status.Ok: return "OK";
            case Status.Attention: return "Attenzione";
            default: return "Critico";
        }
    }

    // Riquadro del PC (vecchia interfaccia): mostra le stesse righe.
    void OnGUI()
    {
        if (!showPanel || lines.Count == 0) return;

        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label);
            style.fontSize = 14;
        }

        float lineH = 22f;
        float width = 700f;
        float height = 42f + lineH * lines.Count;
        GUI.Box(new Rect(240, 10, width, height), "Valutazione (valori provvisori)");

        float y = 34f;
        for (int i = 0; i < lines.Count; i++)
        {
            bool last = i == lines.Count - 1;
            style.normal.textColor = lines[i].color;
            GUI.Label(new Rect(250, y + (last ? 6f : 0f), width - 20, lineH), lines[i].text, style);
            y += lineH;
        }
    }
}