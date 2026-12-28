using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

// Flusso base del gioco (PC e visore): scelta del personaggio, primo manichino con la postazione
// da sistemare, secondo manichino con un'altra postazione da sistemare, e fine.
// Con Random Start, ogni persona parte da una postazione regolata male, con regolazioni
// sbagliate scelte a caso: a ogni partita la partenza è diversa. Se per quella persona la lettura
// risulta già quasi a posto, la partenza viene ripescata, così c'è sempre qualcosa da sistemare.
// Con ActivityManager, una persona è a posto quando la stessa postazione è stata confermata
// con "Invia postura" in tutte e tre le attività (lettura, digitazione, mouse).
// Con BeforeAfterComparison, dopo ogni persona c'è il confronto prima/dopo.
// Finché nessuna delle due persone è completata si può passare all'altra (SwitchPerson); una persona
// completata resta completata fino alla fine. Da ogni schermata si può uscire dal gioco (QuitGame).
// I pulsanti li mostra WorldUI.
// Va messo su un oggetto vuoto chiamato GameManager.
// Testi e pulsanti delle schermate sono pubblici: li mostra il pannello WorldUI.
// Se Use World UI è spento, il gioco usa ancora i vecchi riquadri del PC.
public class GameFlow : MonoBehaviour
{
    public enum State { Selection, First, Transition, Second, End, Comparison }

    [Header("Riferimenti")]
    public ProfileApplier mannequin;
    public ErgoEvaluator evaluator;
    public AngleCalculator angles;
    public GeometryReadout geometry;
    public WorkstationAdjuster workstation;
    public DeskAdjuster desk;
    public AdjustmentPanel panel;
    public FootrestController footrest;
    public MonitorAdjuster monitor;
    [Tooltip("Activity Manager su GameManager. Se vuoto, viene cercato nella scena.")]
    public ActivityManager activities;
    [Tooltip("Mouse Adjuster su Workstation. Se vuoto, viene cercato nella scena.")]
    public MouseAdjuster mouseAdjuster;
    [Tooltip("Before After Comparison su GameManager. Se vuoto, viene cercato nella scena; se manca, niente confronto.")]
    public BeforeAfterComparison comparison;

    [Header("Personaggi (almeno due)")]
    public CharacterProfile[] profiles;

    [Header("Interfaccia")]
    [Tooltip("Se attivo, schermate, valutazione e regolazioni stanno nel pannello WorldUI; i riquadri del PC restano solo per il debug (F1).")]
    public bool useWorldUI = true;

    [Header("Elementi regolabili")]
    [Tooltip("Se spento, la scrivania resta fissa all'altezza di Fixed Desk Offset e il suo cursore non compare.")]
    public bool deskAdjustable = true;
    [Tooltip("Spostamento della scrivania fissa rispetto ai 74 cm (0 = 74 cm).")]
    public float fixedDeskOffset = 0f;

    [Header("Partenza casuale")]
    [Tooltip("Se attivo, ogni persona parte da una postazione con regolazioni sbagliate scelte a caso, diversa a ogni partita. Se spento, usa i valori fissi qui sotto per tutte e due le persone.")]
    public bool randomStart = true;

    [Header("Configurazione di partenza fissa (se Random Start è spento)")]
    [Tooltip("Spostamento della sedia rispetto ai 48 cm iniziali")]
    public float startChairOffset = 0f;
    [Tooltip("Spostamento della scrivania rispetto ai 74 cm iniziali")]
    public float startDeskOffset = -0.03f;
    [Tooltip("Posizione Z della tastiera (1.875 = 15 cm dal bordo)")]
    public float startKeyboardZ = 1.875f;
    [Tooltip("Spostamento in altezza del monitor rispetto alla posizione iniziale (metri)")]
    public float startMonitorHeight = -0.05f;
    [Tooltip("Spostamento in profondità del monitor rispetto alla posizione iniziale (metri)")]
    public float startMonitorDepth = 0f;
    [Tooltip("Distanza del mouse dal bordo destro della tastiera (metri): lontano, da avvicinare.")]
    public float startMouseGap = 0.30f;

    [Header("Transizione")]
    [Tooltip("Secondi in cui resta visibile il risultato (tutte le attività verificate) prima della schermata successiva.")]
    public float transitionDelay = 2f;

    public State state = State.Selection;

    int firstIndex;
    int secondIndex;
    bool showDebug;
    bool reachedActive;
    float reachedTimer;
    string firstConfig = "";
    string secondConfig = "";
    WorkstationSettings missionStart;      // regolazioni all'inizio della persona attuale

    // Postazione di partenza della partita in corso (scelta da RollStart).
    float chairStart;
    float keyboardStart = 1.875f;
    float mouseGapStart = 0.30f;
    float monitorHeightStart;
    float monitorDepthStart;
    bool footrestStart;
    State afterComparison = State.Transition;
    int comparedIndex;
    Coroutine startCheck;
    GUIStyle titleStyle;
    GUIStyle textStyle;
    GUIStyle buttonStyle;

    // Vero durante le due missioni (persona 1 e persona 2).
    public bool IsPlaying { get { return state == State.First || state == State.Second; } }
    // Vero durante il confronto prima/dopo.
    public bool InComparison { get { return state == State.Comparison; } }
    public string FirstConfig { get { return firstConfig; } }
    // Durante la prima persona: l'altra persona, a cui si passa con "Passa a".
    public string OtherPersonName
    {
        get
        {
            if (profiles == null || profiles.Length < 2) return "";
            return profiles[secondIndex].displayName;
        }
    }

    // Si può cambiare persona solo finché nessuna delle due è completata: durante la prima persona
    // e prima che abbia finito. Con la seconda persona la prima è già fatta e resta fatta.
    public bool CanSwitchPerson
    {
        get { return state == State.First && !PersonDone() && profiles != null && profiles.Length >= 2; }
    }
    public string SecondConfig { get { return secondConfig; } }

    // Persona in gioco, nel suo confronto o nel suo riepilogo (vuoto nella scelta e alla fine). Per la telemetria.
    public string CurrentPersonName
    {
        get
        {
            if (profiles == null || profiles.Length < 2) return "";
            int i;
            switch (state)
            {
                case State.First:
                case State.Transition: i = firstIndex; break;
                case State.Second: i = secondIndex; break;
                case State.Comparison: i = comparedIndex; break;
                default: return "";
            }
            return profiles[i] != null ? profiles[i].displayName : "";
        }
    }

    // Vero nei primi fotogrammi di una persona, mentre il gioco controlla che la partenza casuale
    // abbia davvero dei problemi (e se serve ne sceglie un'altra). Per la telemetria.
    public bool StartChecking { get { return startCheck != null; } }

    void Awake()
    {
        if (activities == null) activities = FindAnyObjectByType<ActivityManager>();
        if (mouseAdjuster == null) mouseAdjuster = FindAnyObjectByType<MouseAdjuster>();
        if (comparison == null) comparison = FindAnyObjectByType<BeforeAfterComparison>();
    }

    void Start()
    {
        if (profiles == null || profiles.Length < 2) return;
        GoToSelection();
    }

    // Obiettivo della persona attuale: tutte e tre le attività verificate (o, senza ActivityManager, la sola postura).
    bool PersonDone()
    {
        if (activities != null) return activities.AllVerified;
        return evaluator != null && evaluator.objectiveReached;
    }

    void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.f1Key.wasPressedThisFrame)
        {
            showDebug = !showDebug;
            ApplyVisibility();
        }

        if (IsPlaying && PersonDone())
        {
            // Lascia il tempo di leggere il risultato prima di cambiare schermata.
            if (!reachedActive) { reachedActive = true; reachedTimer = 0f; }
            reachedTimer += Time.deltaTime;

            if (reachedTimer >= transitionDelay)
            {
                reachedActive = false;
                bool first = state == State.First;
                if (first) firstConfig = CurrentConfig() + AttemptsText();
                else secondConfig = CurrentConfig() + AttemptsText();
                State next = first ? State.Transition : State.End;

                if (comparison != null)
                {
                    // Prima di andare avanti: confronto tra la postazione di partenza e quella sistemata.
                    comparedIndex = first ? firstIndex : secondIndex;
                    afterComparison = next;
                    state = State.Comparison;
                    ApplyVisibility();
                    comparison.Begin(missionStart);
                }
                else
                {
                    state = next;
                    ApplyVisibility();
                }
            }
        }
        else
        {
            reachedActive = false;
        }
    }

    // Riepilogo della persona attuale: quante attività con postura ottima e quanti invii non riusciti.
    string AttemptsText()
    {
        if (activities == null) return "";
        int best = activities.ExcellentCount;
        int total = activities.Count;
        string quality;
        if (best == total) quality = "postura ottima in tutte le attività";
        else if (best == 0) quality = "postura corretta, nessuna attività ottima";
        else quality = best == 1 ? $"1 attività ottima su {total}" : $"{best} attività ottime su {total}";

        int n = activities.FailedSubmits;
        string attempts = n == 0 ? "ogni attività al primo invio" : (n == 1 ? "1 invio da ripetere" : $"{n} invii da ripetere");
        return $" ({quality}; {attempts})";
    }

    // Descrive in centimetri la postazione com'è in questo momento.
    string CurrentConfig()
    {
        if (workstation == null || desk == null || panel == null) return "";
        float seat = (panel.seatTopBase + workstation.ChairHeightOffset) * 100f;
        float deskCm = (panel.deskTopBase + desk.DeskHeightOffset) * 100f;
        float edge = (workstation.KeyboardZ - panel.keyboardHalfDepth - panel.deskEdgeZ) * 100f;
        string text = $"sedia {seat:F0} cm, scrivania {deskCm:F0} cm, tastiera a {edge:F0} cm dal bordo";
        if (monitor != null) text += $", monitor con bordo superiore a {monitor.TopEdgeCm:F0} cm";
        if (mouseAdjuster != null) text += $", mouse a {mouseAdjuster.GapCm:F0} cm dalla tastiera";
        if (footrest != null && footrest.IsOn) text += ", con poggiapiedi";
        return text;
    }

    // Sceglie la postazione di partenza della nuova partita: regolazioni sbagliate scelte a caso,
    // oppure i valori fissi dell'Inspector se Random Start è spento.
    void RollStart()
    {
        if (!randomStart)
        {
            chairStart = startChairOffset;
            keyboardStart = startKeyboardZ;
            mouseGapStart = startMouseGap;
            monitorHeightStart = startMonitorHeight;
            monitorDepthStart = startMonitorDepth;
            footrestStart = false;
            return;
        }
        chairStart = WrongChair();
        keyboardStart = WrongKeyboard();
        mouseGapStart = WrongMouseGap();
        monitorHeightStart = WrongMonitorHeight();
        monitorDepthStart = WrongMonitorDepth();
        footrestStart = Random.value < 0.5f;
    }

    // Valori sbagliati per ogni regolazione, sempre dentro i limiti dei cursori.
    // Sedia alta (55-61 cm) o bassa (38-41 cm).
    static float WrongChair() { return Random.value < 0.6f ? Random.Range(0.07f, 0.13f) : Random.Range(-0.10f, -0.07f); }
    // Tastiera lontana: da 18 a 27 cm dal bordo.
    static float WrongKeyboard() { return Random.Range(1.905f, 2.0f); }
    // Mouse staccato dalla tastiera: da 15 a 40 cm.
    static float WrongMouseGap() { return Random.Range(0.15f, 0.40f); }
    // Monitor basso (bordo superiore a 113-121 cm) o alto (138-143 cm).
    static float WrongMonitorHeight() { return Random.value < 0.7f ? Random.Range(-0.15f, -0.07f) : Random.Range(0.10f, 0.15f); }
    // Monitor lontano (50-58 cm dal bordo del piano) o troppo vicino (28-32 cm).
    static float WrongMonitorDepth() { return Random.value < 0.7f ? Random.Range(0.12f, 0.20f) : Random.Range(-0.10f, -0.06f); }

    void SetStartConfiguration()
    {
        if (workstation != null)
        {
            workstation.SetChairHeightOffset(chairStart);
            workstation.SetKeyboardZ(keyboardStart);
        }
        if (desk != null)
        {
            desk.SetDeskHeightOffset(deskAdjustable ? startDeskOffset : fixedDeskOffset);
            desk.useKeys = deskAdjustable;
        }
        if (panel != null) panel.showDesk = deskAdjustable;
        if (evaluator != null) evaluator.deskAdjustable = deskAdjustable;
        if (footrest != null) footrest.SetOn(footrestStart);
        if (monitor != null)
        {
            monitor.SetHeightOffset(monitorHeightStart);
            monitor.SetDepthOffset(monitorDepthStart);
        }
        if (mouseAdjuster != null) mouseAdjuster.SetGap(mouseGapStart);
    }

    // Azzera l'obiettivo e le verifiche delle attività.
    void ResetChecks()
    {
        if (evaluator != null) evaluator.ResetObjective();
        if (activities != null) activities.ResetAll();
    }

    public void GoToSelection()
    {
        if (comparison != null) comparison.End();
        state = State.Selection;
        reachedActive = false;
        RollStart();   // a ogni partita una postazione di partenza diversa
        SetStartConfiguration();
        ResetChecks();
        ApplyVisibility();
    }

    public void StartGame(int first)
    {
        if (profiles == null || profiles.Length < 2 || mannequin == null) return;
        firstIndex = first;
        secondIndex = (first + 1) % profiles.Length;

        if (comparison != null) comparison.End();
        mannequin.Apply(profiles[firstIndex]);
        SetStartConfiguration();
        ResetChecks();
        if (comparison != null) missionStart = comparison.CaptureCurrent();

        reachedActive = false;
        state = State.First;
        ApplyVisibility();
        BeginStartCheck();
    }

    public void ContinueToSecond()
    {
        if (profiles == null || profiles.Length < 2 || mannequin == null) return;
        mannequin.Apply(profiles[secondIndex]);
        RollStart();               // anche la seconda persona parte da una postazione regolata male, nuova
        SetStartConfiguration();
        ResetChecks();
        if (comparison != null) missionStart = comparison.CaptureCurrent();   // la postazione come la trova la seconda persona

        reachedActive = false;
        state = State.Second;
        ApplyVisibility();
        BeginStartCheck();
    }

    // Durante la prima persona passa all'altra: diventa lei la persona 1, con una postazione nuova
    // regolata male, e quella lasciata diventa la persona 2. Le regolazioni fatte finora si perdono.
    public void SwitchPerson()
    {
        if (!CanSwitchPerson) return;
        RollStart();
        StartGame(secondIndex);
    }

    // Con Random Start controlla, dopo qualche fotogramma, che la partenza abbia davvero dei problemi
    // per questa persona; se no, ne pesca un'altra.
    void BeginStartCheck()
    {
        if (!randomStart) return;
        if (startCheck != null) StopCoroutine(startCheck);
        startCheck = StartCoroutine(CheckStartHasProblems());
    }

    IEnumerator CheckStartHasProblems()
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            // Qualche fotogramma perché manichino e valutazione si aggiornino con la nuova postazione.
            for (int f = 0; f < 4; f++) yield return null;
            if (StartIsWrongEnough()) break;
            RollStart();
            SetStartConfiguration();
        }
        ResetChecks();
        if (comparison != null) missionStart = comparison.CaptureCurrent();
        startCheck = null;
    }

    // La lettura (prima attività) deve avere almeno una voce rossa o due gialle. Contano solo piedi,
    // sguardo e distanza dal monitor, che si aggiornano subito: gli angoli sono filtrati e si assestano
    // in qualche secondo. Tastiera e mouse partono sempre lontani, quindi digitazione e mouse hanno già problemi.
    bool StartIsWrongEnough()
    {
        if (evaluator == null) return true;
        int critical = 0;
        int attention = 0;
        foreach (ErgoEvaluator.ReportLine l in evaluator.Lines)
        {
            if (l.label == null || System.Array.IndexOf(jointLabels, l.label) >= 0) continue;
            if (l.status == ErgoEvaluator.Status.Critical) critical++;
            else if (l.status == ErgoEvaluator.Status.Attention) attention++;
        }
        return critical >= 1 || attention >= 2;
    }

    static readonly string[] jointLabels = { "Collo", "Tronco", "Spalla", "Gomito", "Anca", "Ginocchio", "Caviglia" };

    // Chiude il gioco; nell'editor di Unity ferma il Play.
    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // Mostra o nasconde i riquadri del PC in base alla fase del gioco.
    void ApplyVisibility()
    {
        bool playing = IsPlaying;
        if (evaluator != null) evaluator.showPanel = playing && !useWorldUI;
        if (panel != null) panel.visible = playing && !useWorldUI;
        if (angles != null) angles.showOnScreen = playing && showDebug;
        if (geometry != null) geometry.show = playing && showDebug;
        if (activities != null) activities.running = playing;
    }

    string Describe(CharacterProfile p)
    {
        return $"{p.displayName} ({p.heightCm:F0} cm)";
    }

    // ---------- Testi delle schermate (li usano WorldUI e i riquadri del PC) ----------

    // Riga in alto durante le missioni.
    public string HudText()
    {
        if (profiles == null || profiles.Length < 2) return "";
        if (state == State.First) return $"Persona 1 di 2: {Describe(profiles[firstIndex])}";
        if (state == State.Second) return $"Persona 2 di 2: {Describe(profiles[secondIndex])}";
        return "";
    }

    public string ScreenTitle()
    {
        switch (state)
        {
            case State.Selection: return "ErgoQuest";
            case State.Transition: return "Obiettivo raggiunto!";
            case State.End: return "Ottimo lavoro!";
            case State.Comparison: return $"Prima e dopo: {profiles[comparedIndex].displayName}";
            default: return "";
        }
    }

    public string ScreenText()
    {
        if (profiles == null || profiles.Length < 2) return "";
        switch (state)
        {
            case State.Selection:
                return "Chi vuoi aiutare per primo?\nSistema la postazione perché vada bene per leggere, scrivere e usare il mouse, poi premi Invia postura per ogni attività: "
                    + (ErgoEvaluator.ColorsOn
                        ? "senza voci rosse la postura è corretta, con tutte le voci verdi è ottima."
                        : "senza voci critiche la postura è corretta, con tutte le voci a posto è ottima.");
            case State.Transition:
                return $"Hai sistemato la postazione per {profiles[firstIndex].displayName}:\n{firstConfig}.\n\nOra tocca a {Describe(profiles[secondIndex])}, che lavora a un'altra postazione regolata male: sistemala per le tre attività e invia la postura.";
            case State.End:
                return $"{profiles[firstIndex].displayName}: {firstConfig}\n{profiles[secondIndex].displayName}: {secondConfig}\n\nUna postazione regolabile si adatta a persone diverse. Ma anche una postazione ben regolata non basta da sola: cambia spesso posizione, alterna le attività e fai delle pause.";
            case State.Comparison:
                return "A sinistra la postazione com'era all'inizio, a destra quella sistemata da te: il manichino fa la stessa attività in tutte e due. Scegli un'attività per confrontarle.";
            default:
                return "";
        }
    }

    // Testo del pulsante 0 o 1 della schermata; stringa vuota = pulsante assente.
    public string ButtonLabel(int i)
    {
        if (profiles == null || profiles.Length < 2) return "";
        switch (state)
        {
            case State.Selection: return i < 2 ? "Inizia con " + Describe(profiles[i]) : "";
            case State.Transition: return i == 0 ? "Continua" : "";
            case State.End: return i == 0 ? "Ricomincia" : (i == 1 ? "Esci dal gioco" : "");
            case State.Comparison: return i == 0 ? "Continua" : "";
            default: return "";
        }
    }

    public void PressButton(int i)
    {
        switch (state)
        {
            case State.Selection: if (i < 2) StartGame(i); break;
            case State.Transition: if (i == 0) ContinueToSecond(); break;
            case State.End:
                if (i == 0) GoToSelection();
                else if (i == 1) QuitGame();
                break;
            case State.Comparison:
                if (i == 0)
                {
                    if (comparison != null) comparison.End();
                    state = afterComparison;
                    ApplyVisibility();
                }
                break;
        }
    }

    // ---------- Riquadri del PC (solo se Use World UI è spento) ----------

    void EnsureStyles()
    {
        if (titleStyle != null) return;

        titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        titleStyle.normal.textColor = Color.white;

        textStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, alignment = TextAnchor.MiddleCenter, wordWrap = true };
        textStyle.normal.textColor = Color.white;

        buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 16 };
    }

    void OnGUI()
    {
        if (useWorldUI) return;
        if (profiles == null || profiles.Length < 2 || mannequin == null) return;
        EnsureStyles();

        if (IsPlaying) DrawHud();
        else DrawScreen();
    }

    Rect CenterRect(float w, float h)
    {
        return new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
    }

    void DrawHud()
    {
        int number = state == State.First ? 1 : 2;
        int index = state == State.First ? firstIndex : secondIndex;
        Rect r = new Rect(Screen.width - 330f, 10f, 320f, 56f);
        GUI.Box(r, "");
        GUI.Label(new Rect(r.x, r.y + 4, r.width, 24), $"Persona {number} di 2", textStyle);
        GUI.Label(new Rect(r.x, r.y + 26, r.width, 26), Describe(profiles[index]), textStyle);
    }

    void DrawScreen()
    {
        Rect r = CenterRect(580f, 340f);
        GUI.Box(r, "");
        GUI.Label(new Rect(r.x, r.y + 15, r.width, 40), ScreenTitle(), titleStyle);
        GUI.Label(new Rect(r.x + 20, r.y + 60, r.width - 40, 160), ScreenText(), textStyle);

        string a = ButtonLabel(0);
        string b = ButtonLabel(1);
        if (b.Length > 0)
        {
            if (GUI.Button(new Rect(r.x + 40, r.y + 225, r.width - 80, 45), a, buttonStyle)) PressButton(0);
            if (GUI.Button(new Rect(r.x + 40, r.y + 278, r.width - 80, 45), b, buttonStyle)) PressButton(1);
        }
        else if (a.Length > 0)
        {
            if (GUI.Button(new Rect(r.x + 150, r.y + 270, r.width - 300, 45), a, buttonStyle)) PressButton(0);
        }
    }
}