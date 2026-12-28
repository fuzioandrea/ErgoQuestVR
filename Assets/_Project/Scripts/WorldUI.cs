using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

// Pannello del gioco costruito da codice, uguale su PC e nel visore:
// schermata iniziale, schermate (scelta, obiettivo raggiunto, fine), attività, regolazioni,
// pulsante Invia postura, valutazione con i suggerimenti (aggiornata mentre si regola)
// e confronto prima/dopo.
//  - PC: in sovrimpressione sulla destra dello schermo, si usa con il mouse.
//  - Visore: pannello nella scena che si gira verso chi guarda, si usa con i raggi dei controller.
// In fondo alla schermata iniziale, in piccolo, si può accendere la lampada del soffitto
// (spenta all'avvio, non cambia la valutazione).
// Da ogni schermata si può uscire dal gioco (piccolo pulsante in basso a destra) e, finché nessuna
// persona è completata, si può passare all'altra: tutti e due chiedono conferma con un secondo clic,
// per non perdere il lavoro per sbaglio.
// Nel visore il pannello si può spostare con la barra sotto di esso (Pannello Mobile, creata da qui).
// Grafica: angoli arrotondati, pulsanti che si illuminano sotto il puntatore, dissolvenze a ogni
// cambio di fase e suoni: un clic sui pulsanti e un accordo quando la postura inviata è ottima
// (componente Suoni Interfaccia: se manca su GameManager, viene aggiunto da solo).
// Lo costruisce ModeManager all'avvio. Va messo su GameManager.
public class WorldUI : MonoBehaviour
{
    [Header("Riferimenti")]
    public GameFlow flow;
    public ErgoEvaluator evaluator;
    public WorkstationAdjuster workstation;
    public DeskAdjuster desk;
    public MonitorAdjuster monitor;
    public FootrestController footrest;
    [Tooltip("Adjustment Panel su Workstation: da qui si leggono le misure di riferimento per i centimetri.")]
    public AdjustmentPanel measures;
    [Tooltip("Activity Manager su GameManager. Se vuoto, viene cercato nella scena.")]
    public ActivityManager activities;
    [Tooltip("Mouse Adjuster su Workstation. Se vuoto, viene cercato nella scena.")]
    public MouseAdjuster mouseAdjuster;
    [Tooltip("Before After Comparison su GameManager. Se vuoto, viene cercato nella scena.")]
    public BeforeAfterComparison comparison;
    [Tooltip("Ergo Vision su GameManager. Se vuoto, viene cercato nella scena.")]
    public ErgoVision ergoVision;
    [Tooltip("Lampada su Luce Lampada. Se vuoto, viene cercata nella scena; se non c'è, nella schermata iniziale non compare la riga della lampada.")]
    public Lampada lamp;
    [Tooltip("Telemetria su GameManager. Se vuoto, viene cercata nella scena; se manca, viene aggiunta. Con Attiva acceso, all'avvio compare la schermata dei dati della sessione.")]
    public Telemetria telemetria;

    [Header("Pannello nel visore")]
    [Tooltip("Posizione del centro del pannello nella scena (metri).")]
    public Vector3 vrPosition = new Vector3(0.8f, 1.3f, 0.9f);
    [Tooltip("Metri per ogni pixel del pannello: 0.001 = 1 mm.")]
    public float vrScale = 0.001f;
    [Tooltip("Se attivo, il pannello si gira sempre verso chi lo guarda.")]
    public bool faceViewer = true;

    [Header("Dimensioni del pannello (pixel)")]
    public float panelWidth = 640f;
    public float panelHeight = 1080f;

    [Header("Grafica")]
    [Tooltip("All'avvio, prima della scelta della persona, una schermata con il titolo, i passi del gioco e i comandi.")]
    public bool introScreen = true;
    [Tooltip("A ogni cambio di fase la scena riparte dal nero e il contenuto del pannello compare piano.")]
    public bool fades = true;
    [Tooltip("Clic sui pulsanti e accordo quando la postura inviata è ottima. Il volume è nel componente Suoni Interfaccia.")]
    public bool sound = true;
    [Tooltip("Dopo la schermata iniziale, alcune schermate che spiegano comandi e gioco, come nei giochi classici: Avanti, Indietro e Salta.")]
    public bool tutorial = true;
    [Tooltip("Colori della valutazione (verde, giallo, rosso) all'avvio. Si includono o escludono anche dalla schermata iniziale: esclusi, lo stato resta scritto a parole (OK, Attenzione, Critico).")]
    public bool evaluationColors = true;

    static readonly Color backgroundColor = new Color(0.075f, 0.085f, 0.115f, 0.94f);
    static readonly Color cardColor = new Color(0.13f, 0.15f, 0.2f, 1f);
    static readonly Color accentColor = new Color(0.22f, 0.45f, 0.85f, 1f);
    static readonly Color activeColor = new Color(0.2f, 0.6f, 0.35f, 1f);
    static readonly Color failColor = new Color(0.72f, 0.24f, 0.2f, 1f);
    static readonly Color trackColor = new Color(0.3f, 0.32f, 0.36f, 1f);
    static readonly Color secondaryColor = new Color(0.26f, 0.28f, 0.33f, 1f);
    static readonly Color badTextColor = new Color(1f, 0.55f, 0.5f, 1f);
    static readonly Color visionColor = new Color(0.5f, 0.32f, 0.8f, 1f);
    static readonly Color lampColor = new Color(0.66f, 0.46f, 0.12f, 1f);
    static readonly Color headingColor = new Color(0.62f, 0.76f, 1f, 1f);
    static readonly Color hintColor = new Color(0.65f, 0.68f, 0.75f, 1f);

    const float ContentFadeSeconds = 0.35f;

    class SliderRow
    {
        public GameObject root;
        public Text label;
        public Slider slider;
    }

    Canvas canvas;
    RectTransform content;
    CanvasGroup contentGroup;
    Transform viewer;
    Camera pcCamera;
    Font font;
    Sprite rounded;   // rettangolo con angoli arrotondati (pulsanti, riquadri, cursori)
    Sprite circle;    // cerchio (manopola dei cursori, numeri dei passi)
    SuoniInterfaccia uiSounds;
    bool built;
    bool isVR;
    bool showIntro;
    int lastMode = -1;   // 0 schermata, 1 missione, 2 confronto prima/dopo, 3 schermata iniziale
    bool stateKnown;
    GameFlow.State lastState;
    bool wasChecking;
    int checkedActivity;
    string colorIn, colorOut;

    // Dissolvenze: contenuto del pannello (0 = invisibile, 1 = visibile) e nero sulla scena (1 = tutto nero).
    Image fadeImage;
    float contentFade = 1f;
    float viewFade;
    float viewHold;
    float viewSeconds = 0.5f;

    Text header, screenTitle, screenText, activityStatus, evalTitle;
    GameObject introBlock, screenBlock, screenCard, spacerTop, spacerBottom;
    Button buttonA, buttonB, footrestButton, submitButton, visionButton, lampButton, colorsButton;
    Text buttonAText, buttonBText, footrestText, submitText, visionText, lampText, colorsText;
    Image buttonAImage, buttonBImage, footrestImage, visionImage, lampImage, colorsImage;
    Text introColorsStep;     // passo 2 della schermata iniziale: spiega i colori o le tre parole
    int introColorsShown = -1;

    // Schermata dei dati della sessione (telemetria): codice utente con il tastierino e condizione A, B o C.
    GameObject dataBlock, dataCondList;
    Text dataCodeText, dataCondText, dataFileText, dataConfirmText;
    Image dataCondImage, dataConfirmImage;
    Button dataConfirm;
    readonly List<Image> dataCondOptionImages = new List<Image>();
    bool showData;
    string dataCode = "";
    string dataCond = "";
    string dataPreviewKey;
    string dataFileName = "";
    static readonly string[] Conditions = { "A", "B", "C" };
    const int MaxCodeDigits = 6;
    static readonly UnityEngine.InputSystem.Key[] DigitKeys =
    {
        UnityEngine.InputSystem.Key.Digit0, UnityEngine.InputSystem.Key.Digit1, UnityEngine.InputSystem.Key.Digit2,
        UnityEngine.InputSystem.Key.Digit3, UnityEngine.InputSystem.Key.Digit4, UnityEngine.InputSystem.Key.Digit5,
        UnityEngine.InputSystem.Key.Digit6, UnityEngine.InputSystem.Key.Digit7, UnityEngine.InputSystem.Key.Digit8,
        UnityEngine.InputSystem.Key.Digit9
    };
    static readonly UnityEngine.InputSystem.Key[] NumpadKeys =
    {
        UnityEngine.InputSystem.Key.Numpad0, UnityEngine.InputSystem.Key.Numpad1, UnityEngine.InputSystem.Key.Numpad2,
        UnityEngine.InputSystem.Key.Numpad3, UnityEngine.InputSystem.Key.Numpad4, UnityEngine.InputSystem.Key.Numpad5,
        UnityEngine.InputSystem.Key.Numpad6, UnityEngine.InputSystem.Key.Numpad7, UnityEngine.InputSystem.Key.Numpad8,
        UnityEngine.InputSystem.Key.Numpad9
    };

    // Tutorial: schermate con titolo, testo, Indietro, Avanti e Salta.
    GameObject tutorialBlock;
    Text tutorialCounter, tutorialTitle, tutorialText, tutorialNextText;
    Button tutorialBack;
    Image tutorialBackImage;
    bool showTutorial;
    int tutorialPage;
    int tutorialShownPage = -1;
    int tutorialShownColors = -1;
    static readonly string[] TutorialTitles =
    {
        "Il tuo compito", "Guardarsi intorno", "Regolare la postazione",
        "Leggere la valutazione", "Inviare la postura", "Prima e dopo"
    };

    // Schermata mostrata prima del gioco, fuori dalle fasi di GameFlow (per la telemetria): vuoto durante il gioco.
    public string SchermataAttuale
    {
        get
        {
            if (flow == null || flow.state != GameFlow.State.Selection) return "";
            if (showData) return "Dati della sessione";
            if (showIntro) return "Schermata iniziale";
            if (showTutorial) return "Tutorial";
            return "";
        }
    }
    SliderRow chairRow, deskRow, keyboardRow, mouseRow, monitorHeightRow, monitorDepthRow;

    // Uscita dal gioco (in ogni schermata) e cambio di persona (durante le missioni), con conferma.
    Button switchButton;
    Text switchText;
    Image switchImage;
    GameObject cornerQuit;   // "Esci dal gioco" in basso a destra (alla fine c'è già il pulsante B)
    readonly List<Text> quitTexts = new List<Text>();
    readonly List<Image> quitImages = new List<Image>();
    string armed = "";       // pulsante in attesa di conferma: "esci" o "cambia"
    float armedUntil;
    const float ConfirmSeconds = 3f;

    Vector3 vrHome;          // posizione normale del pannello nel visore (cambia se chi gioca lo sposta)
    Button[] activityButtons;
    Text[] activityTexts;
    Image[] activityImages;
    Outline[] activityOutlines;
    readonly List<Text> evalLines = new List<Text>();

    // Confronto prima/dopo
    GameObject comparisonBlock;
    Text compTitle, compText, compSubtitle, compSummary, compContinueText;
    Text[] compActivityTexts;
    Image[] compActivityImages;
    Outline[] compActivityOutlines;
    readonly List<Text> compRows = new List<Text>();
    readonly List<SliderRow> sliderRows = new List<SliderRow>();
    readonly List<GameObject> gameItems = new List<GameObject>();

    // Crea il pannello. vr = true: pannello nella scena; false: sovrimpressione sullo schermo del PC.
    public void Build(bool vr, Camera cam)
    {
        if (built) return;
        isVR = vr;
        ErgoEvaluator.ColorsOn = evaluationColors;
        viewer = cam != null ? cam.transform : null;
        font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font == null) Debug.LogError("WorldUI: carattere LegacyRuntime.ttf non trovato.");

        if (activities == null) activities = FindAnyObjectByType<ActivityManager>();
        if (mouseAdjuster == null) mouseAdjuster = FindAnyObjectByType<MouseAdjuster>();
        if (comparison == null) comparison = FindAnyObjectByType<BeforeAfterComparison>();
        if (ergoVision == null) ergoVision = FindAnyObjectByType<ErgoVision>();
        if (lamp == null) lamp = FindAnyObjectByType<Lampada>();

        uiSounds = GetComponent<SuoniInterfaccia>();
        if (uiSounds == null) uiSounds = gameObject.AddComponent<SuoniInterfaccia>();

        rounded = MakeRoundedSprite(64, 24);
        circle = MakeRoundedSprite(64, 32);
        int uiLayer = LayerMask.NameToLayer("UI");

        GameObject canvasGO = new GameObject("PannelloErgoQuest", typeof(RectTransform));
        canvas = canvasGO.AddComponent<Canvas>();
        CanvasScaler scaler = canvasGO.AddComponent<CanvasScaler>();
        canvasGO.AddComponent<GraphicRaycaster>();

        // Su PC la dissolvenza è un'immagine nera a tutto schermo, disegnata sotto il pannello.
        if (!vr) fadeImage = AddFullImage(canvasGO.transform, "Dissolvenza", Color.black);

        // Sfondo separato dal contenuto: il contenuto può comparire piano senza scoprire lo sfondo.
        GameObject backgroundGO = new GameObject("Sfondo", typeof(RectTransform), typeof(Image));
        backgroundGO.transform.SetParent(canvasGO.transform, false);
        RectTransform background = backgroundGO.GetComponent<RectTransform>();
        Image backgroundImage = backgroundGO.GetComponent<Image>();

        GameObject contentGO = new GameObject("Contenuto", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(CanvasGroup));
        content = contentGO.GetComponent<RectTransform>();
        content.SetParent(canvasGO.transform, false);
        contentGroup = contentGO.GetComponent<CanvasGroup>();

        if (vr)
        {
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = cam;
            canvasGO.AddComponent<TrackedDeviceGraphicRaycaster>();
            scaler.dynamicPixelsPerUnit = 4f;   // testo più nitido nel visore

            RectTransform rt = canvasGO.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(panelWidth, panelHeight);
            rt.position = vrPosition;
            rt.localScale = Vector3.one * vrScale;
            vrHome = vrPosition;

            Stretch(background);
            Stretch(content);

            // Nel visore il pannello ha gli angoli arrotondati e un bordo chiaro sottile.
            SetRounded(backgroundImage, 1f);
            backgroundImage.color = backgroundColor;
            Outline rim = backgroundGO.AddComponent<Outline>();
            rim.effectColor = new Color(1f, 1f, 1f, 0.12f);
            rim.effectDistance = new Vector2(2f, -2f);

            BuildVrFade(cam, uiLayer);
        }
        else
        {
            pcCamera = cam;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;

            // Colonna a tutta altezza sul lato destro dello schermo.
            PlaceRightColumn(content);
            PlaceRightColumn(background);

            // Su PC lo sfondo è pieno: sotto il pannello nessuna camera ridisegna l'immagine.
            Color bg = backgroundColor;
            bg.a = 1f;
            backgroundImage.color = bg;

            // Linea sottile tra la scena e il pannello.
            Image edge = AddFullImage(background, "Bordo", new Color(1f, 1f, 1f, 0.08f));
            RectTransform er = edge.rectTransform;
            er.anchorMin = new Vector2(0f, 0f);
            er.anchorMax = new Vector2(0f, 1f);
            er.pivot = new Vector2(0f, 0.5f);
            er.sizeDelta = new Vector2(2f, 0f);
            er.anchoredPosition = Vector2.zero;
        }

        VerticalLayoutGroup layout = contentGO.GetComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(24, 24, 16, 16);
        layout.spacing = 4f;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        // Spazio elastico sopra e (più avanti) sotto: centra in verticale la schermata iniziale e le schermate.
        spacerTop = AddSpacer(content);

        // Schermata iniziale (solo all'avvio)
        showIntro = introScreen;
        if (introScreen) BuildIntro();

        // Schermata dei dati della sessione: prima di tutto, se la telemetria è attiva
        if (telemetria == null) telemetria = FindAnyObjectByType<Telemetria>();
        if (telemetria == null) telemetria = gameObject.AddComponent<Telemetria>();
        showData = telemetria.attiva;
        if (showData) BuildDataScreen();

        // Tutorial: dopo la schermata iniziale (o subito, se la schermata iniziale è spenta)
        if (tutorial) BuildTutorial();
        showTutorial = tutorial && !introScreen;

        // Schermate: scelta, obiettivo raggiunto, fine
        screenBlock = AddBlock(content, "Schermata", 14f);
        screenTitle = AddText(screenBlock.transform, "", 38, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        screenCard = AddCard(screenBlock.transform, 22, 0f);
        screenText = AddText(screenCard.transform, "", 21, FontStyle.Normal, TextAnchor.UpperCenter, 0f);
        buttonA = AddButton(screenBlock.transform, out buttonAText, () => Press(0), 60f, 22);
        buttonB = AddButton(screenBlock.transform, out buttonBText, () => Press(1), 60f, 22);
        buttonAImage = buttonA.GetComponent<Image>();
        buttonBImage = buttonB.GetComponent<Image>();

        spacerBottom = AddSpacer(content);

        // In alto durante le missioni: passare all'altra persona
        switchButton = AddButton(content, out switchText, PressSwitch, 40f, 17);
        switchImage = switchButton.GetComponent<Image>();
        gameItems.Add(switchButton.gameObject);

        // Riga in alto durante le missioni
        header = AddText(content, "", 22, FontStyle.Bold, TextAnchor.MiddleLeft, 32f);
        gameItems.Add(header.gameObject);

        // Attività: tre pulsanti per scegliere cosa fa il manichino, e una riga per gli esiti
        if (activities != null)
        {
            GameObject row = AddActivityRow(content, out activityButtons, out activityTexts, out activityImages, out activityOutlines);
            gameItems.Add(row);

            activityStatus = AddText(content, "", 18, FontStyle.Bold, TextAnchor.MiddleLeft, 0f);
            gameItems.Add(activityStatus.gameObject);
        }

        // Regolazioni
        Text adjTitle = AddText(content, "Regolazioni", 20, FontStyle.Bold, TextAnchor.MiddleLeft, 34f);
        adjTitle.color = headingColor;
        gameItems.Add(adjTitle.gameObject);

        if (workstation != null)
            chairRow = AddSliderRow(content, workstation.chairMin, workstation.chairMax, v => workstation.SetChairHeightOffset(v));
        if (desk != null)
            deskRow = AddSliderRow(content, desk.deskMin, desk.deskMax, v => desk.SetDeskHeightOffset(v));
        if (workstation != null)
            keyboardRow = AddSliderRow(content, workstation.keyboardMinZ, workstation.keyboardMaxZ, v => workstation.SetKeyboardZ(v));
        if (mouseAdjuster != null)
            mouseRow = AddSliderRow(content, mouseAdjuster.gapMin, mouseAdjuster.gapMax, v => mouseAdjuster.SetGap(v));
        if (monitor != null)
        {
            monitorHeightRow = AddSliderRow(content, monitor.heightMin, monitor.heightMax, v => monitor.SetHeightOffset(v));
            monitorDepthRow = AddSliderRow(content, monitor.depthMin, monitor.depthMax, v => monitor.SetDepthOffset(v));
        }
        foreach (SliderRow r in sliderRows) gameItems.Add(r.root);

        if (footrest != null)
        {
            footrestButton = AddButton(content, out footrestText, () => footrest.SetOn(!footrest.IsOn), 52f, 20);
            footrestImage = footrestButton.GetComponent<Image>();
            gameItems.Add(footrestButton.gameObject);
        }

        // Ergo Vision: pallini colorati sulle articolazioni
        if (ergoVision != null)
        {
            visionButton = AddButton(content, out visionText, ToggleVision, 52f, 20);
            visionImage = visionButton.GetComponent<Image>();
            gameItems.Add(visionButton.gameObject);
        }

        // Invio della postura per l'attività in corso
        if (activities != null)
        {
            submitButton = AddButton(content, out submitText, Submit, 60f, 23);
            gameItems.Add(submitButton.gameObject);
        }

        // Valutazione con i suggerimenti: in fondo, perché la sua lunghezza cambia
        evalTitle = AddText(content, "Valutazione (valori provvisori)", 20, FontStyle.Bold, TextAnchor.MiddleLeft, 0f);
        evalTitle.color = headingColor;
        gameItems.Add(evalTitle.gameObject);
        for (int i = 0; i < 14; i++)
            evalLines.Add(AddText(content, "", 17, FontStyle.Normal, TextAnchor.MiddleLeft, 0f));

        // Confronto prima/dopo: blocco a parte, visibile solo durante il confronto
        comparisonBlock = AddBlock(content, "Confronto", 6f);
        Transform block = comparisonBlock.transform;

        compTitle = AddText(block, "", 30, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        compText = AddText(block, "", 19, FontStyle.Normal, TextAnchor.UpperCenter, 0f);
        if (activities != null)
        {
            Button[] unused;
            AddActivityRow(block, out unused, out compActivityTexts, out compActivityImages, out compActivityOutlines);
        }
        compSubtitle = AddText(block, "", 20, FontStyle.Bold, TextAnchor.MiddleLeft, 0f);
        compSubtitle.color = headingColor;
        compSummary = AddText(block, "", 18, FontStyle.Bold, TextAnchor.MiddleLeft, 0f);
        for (int i = 0; i < 14; i++)
            compRows.Add(AddText(block, "", 17, FontStyle.Normal, TextAnchor.MiddleLeft, 0f));
        Button compContinue = AddButton(block, out compContinueText, () => Press(0), 58f, 22);
        compContinue.name = "Continua";

        // "Esci dal gioco": piccolo, in basso a destra del pannello, fuori dall'impaginazione,
        // in tutte le schermate tranne la fine (che ha già il suo pulsante).
        cornerQuit = AddQuitButton(content, 0f, 15).gameObject;
        cornerQuit.AddComponent<LayoutElement>().ignoreLayout = true;
        RectTransform cr = cornerQuit.GetComponent<RectTransform>();
        cr.anchorMin = new Vector2(1f, 0f);
        cr.anchorMax = new Vector2(1f, 0f);
        cr.pivot = new Vector2(1f, 0f);
        cr.sizeDelta = new Vector2(150f, 34f);
        cr.anchoredPosition = new Vector2(-16f, 14f);

        // Livello UI, come per i pannelli XR della scena
        if (uiLayer >= 0) SetLayer(canvasGO.transform, uiLayer);

        // Nel visore il pannello si sposta tenendo premuto il grilletto sulla barra sotto di esso.
        if (vr) PannelloMobile.Create(this, canvasGO.GetComponent<RectTransform>(), viewer, rounded);

        built = true;
        Refresh(true);

        // All'avvio la scena compare dal nero (mezzo secondo).
        StartViewFade(0.1f, 0.4f);
        UpdateFades();
    }

    // Schermata iniziale: titolo, a cosa serve il gioco, i tre passi e i comandi.
    void BuildIntro()
    {
        introBlock = AddBlock(content, "Schermata iniziale", 12f);
        Transform t = introBlock.transform;

        AddText(t, "ErgoQuest", 64, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        Text tagline = AddText(t, "Impara a sistemare la postazione di lavoro al computer", 22, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        tagline.color = headingColor;

        GameObject card = AddCard(t, 22, 14f);
        AddText(card.transform, "Aiuterai due persone di statura diversa, ognuna alla sua postazione regolata male: sistemala perché vada bene per leggere, scrivere e usare il mouse.",
            20, FontStyle.Normal, TextAnchor.UpperLeft, 0f);
        AddStep(card.transform, 1, "Scegli chi aiutare per primo.");
        introColorsStep = AddStep(card.transform, 2, ColorsStepText());
        AddStep(card.transform, 3, "Premi Invia postura per lettura, digitazione e mouse, poi guarda il confronto tra prima e dopo.");

        Text startText;
        AddButton(t, out startText, StartFromIntro, 66f, 26);
        startText.text = "Inizia";

        string controls = isVR
            ? "Punta il raggio del controller sul pannello e premi il grilletto per usare pulsanti e cursori. Per spostare il pannello tieni premuto il grilletto sulla barra sotto di esso e muovi il controller; con un clic sulla barra il pannello si avvicina a te."
            : "Clic sinistro su pulsanti e cursori. Tieni premuto il tasto destro e muovi il mouse per girare la vista, usa la rotella per avvicinarti e i tasti da 1 a 4 per le viste già pronte.";
        Text hint = AddText(t, controls, 17, FontStyle.Normal, TextAnchor.MiddleCenter, 0f);
        hint.color = hintColor;

        if (lamp != null) AddOptionRow(t, "Lampada", "Lampada del soffitto", ToggleLamp, out lampButton, out lampText, out lampImage);
        AddOptionRow(t, "Colori", "Colori della valutazione", ToggleColors, out colorsButton, out colorsText, out colorsImage);
    }

    // Passo 2 della schermata iniziale: con i colori spiega rosso, giallo e verde,
    // senza colori le tre parole che il pannello scrive accanto a ogni voce.
    string ColorsStepText()
    {
        if (!ErgoEvaluator.ColorsOn)
            return "Regola la postazione seguendo i suggerimenti: Critico da correggere, Attenzione da tenere d'occhio, OK a posto.";
        return "Regola la postazione seguendo i suggerimenti: "
            + Colored("rosso", ErgoEvaluator.Status.Critical) + " da correggere, "
            + Colored("giallo", ErgoEvaluator.Status.Attention) + " da tenere d'occhio, "
            + Colored("verde", ErgoEvaluator.Status.Ok) + " a posto.";
    }

    // ---------- Tutorial ----------

    // Schermate del tutorial: contatore, titolo, testo in un riquadro, Indietro e Avanti, e Salta in piccolo.
    // Spiegano comandi e regole del gioco senza anticipare le soluzioni ergonomiche.
    void BuildTutorial()
    {
        tutorialBlock = AddBlock(content, "Tutorial", 14f);
        Transform t = tutorialBlock.transform;

        tutorialCounter = AddText(t, "", 18, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        tutorialCounter.color = headingColor;
        tutorialTitle = AddText(t, "", 36, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);

        GameObject card = AddCard(t, 26, 0f);
        card.AddComponent<LayoutElement>().minHeight = 360f;   // stessa altezza per tutte le pagine: i pulsanti non saltano
        tutorialText = AddText(card.transform, "", 21, FontStyle.Normal, TextAnchor.UpperLeft, 0f);

        GameObject row = AddButtonRow(t, 64f);
        Text backText;
        tutorialBack = AddButton(row.transform, out backText, TutorialBack, 0f, 22);
        backText.text = "Indietro";
        tutorialBackImage = tutorialBack.GetComponent<Image>();
        AddButton(row.transform, out tutorialNextText, TutorialNext, 0f, 22);

        Text skipText;
        Button skip = AddButton(t, out skipText, SkipTutorial, 40f, 17);
        skipText.text = "Salta il tutorial";
        skip.GetComponent<Image>().color = secondaryColor;
    }

    // Testo di ogni pagina: cambia tra PC e visore (comandi) e con i colori inclusi o esclusi.
    string TutorialPageText(int page)
    {
        bool colors = ErgoEvaluator.ColorsOn;
        switch (page)
        {
            case 0:
                return "Due persone di statura diversa lavorano al computer in una postazione regolata male. "
                    + "Il tuo compito è sistemare la postazione per ognuna, perché stia bene mentre legge, scrive e usa il mouse.\n\n"
                    + "Puoi cambiare l'altezza della sedia, la posizione di tastiera, mouse e monitor e mettere o togliere il poggiapiedi. Queste schermate spiegano come si gioca: puoi rileggerle con «Indietro» o saltarle.";
            case 1:
                if (isVR)
                    return "Il manichino è la persona che stai aiutando: muovi la testa e cammina nella stanza per guardarlo da vicino e da ogni lato.\n\n"
                        + "• Il pannello si usa puntando il raggio del controller e premendo il grilletto.\n"
                        + "• Per spostare il pannello tieni premuto il grilletto sulla barra sotto di esso e muovi il controller; con un clic sulla barra si avvicina a te.\n"
                        + "• Se ti sei girato, tieni premuto il tasto Meta del controller destro per tornare al punto di partenza.";
                return "Il manichino è la persona che stai aiutando. Per guardarlo da ogni lato:\n\n"
                    + "• tieni premuto il tasto destro del mouse e muovilo per girare la vista;\n"
                    + "• usa la rotella per avvicinarti o allontanarti;\n"
                    + "• premi i tasti da 1 a 4 per le viste pronte: lato destro, tre quarti da dietro, da dietro e lato sinistro.";
            case 2:
                return "Nel pannello, sotto «Regolazioni», ci sono i cursori della postazione: altezza della sedia e della scrivania (quando è regolabile), distanza della tastiera dal bordo, distanza del mouse dalla tastiera, altezza e distanza del monitor. "
                    + (isVR ? "Punta il raggio su un cursore, tieni premuto il grilletto e trascinalo." : "Trascinali con il mouse.")
                    + " Il pulsante «Poggiapiedi» lo mette o lo toglie. Il manichino si adatta subito a ogni regolazione.\n\n"
                    + "In alto scegli l'attività: lettura, digitazione o uso del mouse. Ogni attività cambia la posizione delle mani e le voci da controllare.";
            case 3:
                string critical = colors ? Colored("Critico", ErgoEvaluator.Status.Critical) : "Critico";
                string attention = colors ? Colored("Attenzione", ErgoEvaluator.Status.Attention) : "Attenzione";
                string ok = colors ? Colored("OK", ErgoEvaluator.Status.Ok) : "OK";
                string vision = isVR ? "Il pulsante Ergo Vision" : "Ergo Vision (pulsante o tasto V)";
                return "Sotto le regolazioni il gioco valuta la postura voce per voce: collo, tronco, braccia, gambe, piedi, sguardo e distanza dal monitor.\n\n"
                    + $"• {critical}: da correggere;\n• {attention}: da tenere d'occhio;\n• {ok}: a posto.\n\n"
                    + "Accanto a ogni voce da sistemare c'è un suggerimento. " + vision + " mostra le stesse misure direttamente sul manichino.";
            case 4:
                return "Quando la postura ti sembra a posto, premi «Invia postura»: il gioco la controlla per qualche istante. "
                    + "Senza voci critiche la postura è corretta, con tutte le voci a posto è ottima; se resta una voce critica, segui il suggerimento e invia di nuovo.\n\n"
                    + "Conferma così lettura, digitazione e uso del mouse: dopo ogni invio riuscito il gioco passa all'attività successiva. "
                    + "Se poi cambi una regolazione che conta per un'attività già confermata (per esempio la sedia), quell'attività va inviata di nuovo: la persona è a posto quando tutte e tre sono confermate insieme.";
            default:
                return "Con le tre attività confermate vedrai il confronto tra la postazione di partenza e quella sistemata da te, con il manichino che fa la stessa attività in tutte e due. "
                    + "Poi tocca alla seconda persona, che parte da un'altra postazione regolata male; alla fine trovi il riepilogo.\n\n"
                    + "Durante la prima persona puoi passare all'altra con il pulsante in alto. Puoi uscire in ogni momento con «Esci dal gioco» in basso a destra.\n\n"
                    + "Pronto? Premi «Inizia a giocare».";
        }
    }

    // Aggiorna la pagina quando cambia (o quando cambiano i colori) e la registra nella telemetria.
    void RefreshTutorial()
    {
        TutorialKeys();
        if (tutorialText == null || !showTutorial) return;

        int colors = ErgoEvaluator.ColorsOn ? 1 : 0;
        if (tutorialPage == tutorialShownPage && colors == tutorialShownColors) return;
        bool newPage = tutorialPage != tutorialShownPage;
        tutorialShownPage = tutorialPage;
        tutorialShownColors = colors;

        int count = TutorialTitles.Length;
        SetText(tutorialCounter, $"Tutorial · {tutorialPage + 1} di {count}");
        SetText(tutorialTitle, TutorialTitles[tutorialPage]);
        tutorialText.text = TutorialPageText(tutorialPage);
        SetText(tutorialNextText, tutorialPage == count - 1 ? "Inizia a giocare" : "Avanti");
        bool canGoBack = tutorialPage > 0;
        tutorialBack.interactable = canGoBack;
        tutorialBackImage.color = canGoBack ? secondaryColor : trackColor;

        if (newPage)
        {
            StartContentFade();
            if (telemetria != null) telemetria.Annota("Tutorial", $"pagina {tutorialPage + 1} di {count}: {TutorialTitles[tutorialPage]}");
        }
    }

    void TutorialNext()
    {
        if (!showTutorial) return;
        if (tutorialPage < TutorialTitles.Length - 1) tutorialPage++;
        else FinishTutorial("completato");
    }

    void TutorialBack()
    {
        if (showTutorial && tutorialPage > 0) tutorialPage--;
    }

    void SkipTutorial()
    {
        if (showTutorial) FinishTutorial($"saltato alla pagina {tutorialPage + 1}");
    }

    void FinishTutorial(string how)
    {
        if (telemetria != null) telemetria.Annota("Tutorial", how);
        showTutorial = false;
    }

    // Su PC: freccia destra o Invio per andare avanti, freccia sinistra per tornare indietro.
    void TutorialKeys()
    {
        if (isVR) return;
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return;
        if (kb.rightArrowKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) TutorialNext();
        else if (kb.leftArrowKey.wasPressedThisFrame) TutorialBack();
    }

    // ---------- Dati della sessione (telemetria) ----------

    // Schermata compilata da chi conduce la prova: codice utente (solo numeri, con il tastierino)
    // e condizione (menu a tendina A, B, C). Conferma apre il file della telemetria.
    void BuildDataScreen()
    {
        dataBlock = AddBlock(content, "Dati della sessione", 12f);
        Transform t = dataBlock.transform;

        AddText(t, "Dati della sessione", 40, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        Text note = AddText(t, "Da compilare a cura di chi conduce la prova, prima di iniziare.", 18, FontStyle.Normal, TextAnchor.MiddleCenter, 0f);
        note.color = hintColor;

        GameObject card = AddCard(t, 22, 10f);
        Text codeLabel = AddText(card.transform, "Codice utente", 20, FontStyle.Bold, TextAnchor.MiddleLeft, 0f);
        codeLabel.color = headingColor;

        // Il codice inserito, in un riquadro scuro come un campo di testo.
        GameObject field = new GameObject("Campo codice", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        field.transform.SetParent(card.transform, false);
        Image fieldImage = field.GetComponent<Image>();
        SetRounded(fieldImage, 2f);
        fieldImage.color = backgroundColor;
        fieldImage.raycastTarget = false;
        field.GetComponent<LayoutElement>().preferredHeight = 56f;
        dataCodeText = AddText(field.transform, "", 34, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        Stretch(dataCodeText.rectTransform);

        // Tastierino: funziona con il mouse e con il raggio del controller.
        string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "Azzera", "0", "Cancella" };
        for (int r = 0; r < 4; r++)
        {
            GameObject row = AddButtonRow(card.transform, 64f);
            for (int c = 0; c < 3; c++)
            {
                string key = keys[r * 3 + c];
                Text label;
                Button b = AddButton(row.transform, out label, () => PressKey(key), 0f, key.Length == 1 ? 26 : 18);
                label.text = key;
                b.GetComponent<Image>().color = secondaryColor;
            }
        }

        Text condLabel = AddText(card.transform, "Condizione", 20, FontStyle.Bold, TextAnchor.MiddleLeft, 0f);
        condLabel.color = headingColor;
        Button condButton = AddButton(card.transform, out dataCondText, ToggleConditionList, 50f, 22);
        dataCondImage = condButton.GetComponent<Image>();

        // Menu a tendina fatto con pulsanti del pannello: il Dropdown di Unity nel visore non risponde bene al raggio.
        dataCondList = new GameObject("Elenco condizioni", typeof(RectTransform), typeof(VerticalLayoutGroup));
        dataCondList.transform.SetParent(card.transform, false);
        SetupColumn(dataCondList.GetComponent<VerticalLayoutGroup>(), 0, 6f);
        foreach (string condition in Conditions)
        {
            string value = condition;
            Text label;
            Button b = AddButton(dataCondList.transform, out label, () => ChooseCondition(value), 44f, 22);
            label.text = "Condizione " + value;
            dataCondOptionImages.Add(b.GetComponent<Image>());
        }
        dataCondList.SetActive(false);

        dataConfirm = AddButton(t, out dataConfirmText, ConfirmData, 62f, 24);
        dataConfirmImage = dataConfirm.GetComponent<Image>();
        dataConfirmText.text = "Conferma";

        dataFileText = AddText(t, "", 17, FontStyle.Normal, TextAnchor.MiddleCenter, 0f);
        dataFileText.color = hintColor;
    }

    // Riga di pulsanti della stessa larghezza (tastierino).
    GameObject AddButtonRow(Transform parent, float height)
    {
        GameObject row = new GameObject("Riga", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        HorizontalLayoutGroup h = row.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 8f;
        h.childAlignment = TextAnchor.MiddleCenter;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = true;
        h.childForceExpandHeight = true;
        LayoutElement le = row.GetComponent<LayoutElement>();
        le.preferredHeight = height;
        le.flexibleHeight = 0f;   // altezza fissa: senza questo la riga si allunga per riempire il pannello
        return row;
    }

    void PressKey(string key)
    {
        if (key == "Azzera") dataCode = "";
        else if (key == "Cancella") { if (dataCode.Length > 0) dataCode = dataCode.Substring(0, dataCode.Length - 1); }
        else if (dataCode.Length < MaxCodeDigits) dataCode += key;
    }

    void ToggleConditionList()
    {
        if (dataCondList != null) dataCondList.SetActive(!dataCondList.activeSelf);
    }

    void ChooseCondition(string value)
    {
        dataCond = value;
        if (dataCondList != null) dataCondList.SetActive(false);
    }

    // Conferma: apre il file e passa alla schermata iniziale. Se il file non si crea, il motivo compare sotto.
    void ConfirmData()
    {
        if (dataCode.Length == 0 || dataCond.Length == 0 || telemetria == null) return;
        if (!telemetria.AvviaSessione(dataCode, dataCond)) return;
        showData = false;
    }

    // Codice, condizione, Conferma attivo solo con tutti e due, e sotto il nome del file che verrà creato.
    // Su PC si possono usare anche i numeri della tastiera, Backspace per cancellare e Invio per confermare.
    void RefreshDataScreen()
    {
        DataKeys();
        if (dataCodeText == null) return;

        SetText(dataCodeText, dataCode.Length > 0 ? dataCode : "—");
        bool open = dataCondList != null && dataCondList.activeSelf;
        string arrow = open ? "  ▲" : "  ▼";
        SetText(dataCondText, (dataCond.Length > 0 ? "Condizione " + dataCond : "Scegli la condizione") + arrow);
        dataCondImage.color = dataCond.Length > 0 ? accentColor : secondaryColor;
        for (int i = 0; i < dataCondOptionImages.Count; i++)
            dataCondOptionImages[i].color = Conditions[i] == dataCond ? accentColor : secondaryColor;

        bool ready = dataCode.Length > 0 && dataCond.Length > 0;
        dataConfirm.interactable = ready;
        dataConfirmImage.color = ready ? accentColor : secondaryColor;

        string key = dataCode + "_" + dataCond;
        if (key != dataPreviewKey)
        {
            dataPreviewKey = key;
            dataFileName = ready && telemetria != null ? telemetria.NomeFile(dataCode, dataCond) : "";
        }
        string info = ready ? "Il file sarà: " + dataFileName : "Inserisci il codice e scegli la condizione.";
        if (telemetria != null && telemetria.Errore.Length > 0) info = "Impossibile creare il file: " + telemetria.Errore;
        SetText(dataFileText, info);
    }

    void DataKeys()
    {
        if (isVR) return;
        UnityEngine.InputSystem.Keyboard kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb == null) return;
        for (int d = 0; d < 10; d++)
            if (kb[DigitKeys[d]].wasPressedThisFrame || kb[NumpadKeys[d]].wasPressedThisFrame) PressKey(d.ToString());
        if (kb.backspaceKey.wasPressedThisFrame) PressKey("Cancella");
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) ConfirmData();
    }

    // Pulsante "Esci dal gioco" (grigio). Al primo clic diventa rosso e chiede conferma per qualche secondo.
    // Lo usa il pulsantino in basso a destra; la lista permette di averne altri con lo stesso comportamento.
    Button AddQuitButton(Transform parent, float height, int fontSize)
    {
        Text label;
        Button b = AddButton(parent, out label, PressQuit, height, fontSize);
        b.name = "Esci dal gioco";
        quitTexts.Add(label);
        quitImages.Add(b.GetComponent<Image>());
        return b;
    }

    // Riga discreta in fondo alla schermata iniziale: un'etichetta e un piccolo pulsante che mostra
    // lo stato dell'opzione (lampada spenta o accesa, colori inclusi o esclusi) e, premuto, lo cambia.
    // Le etichette hanno la stessa larghezza, così i pulsanti delle due righe stanno in colonna.
    void AddOptionRow(Transform parent, string name, string labelText, UnityAction onClick, out Button button, out Text text, out Image image)
    {
        GameObject row = new GameObject(name, typeof(RectTransform), typeof(HorizontalLayoutGroup));
        row.transform.SetParent(parent, false);
        HorizontalLayoutGroup h = row.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 12f;
        h.childAlignment = TextAnchor.MiddleCenter;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;
        LayoutElement rowSize = row.AddComponent<LayoutElement>();
        rowSize.preferredHeight = 40f;
        rowSize.flexibleHeight = 0f;

        Text label = AddText(row.transform, labelText, 17, FontStyle.Normal, TextAnchor.MiddleRight, 0f);
        label.color = hintColor;
        label.gameObject.AddComponent<LayoutElement>().preferredWidth = 220f;

        button = AddButton(row.transform, out text, onClick, 0f, 17);
        image = button.GetComponent<Image>();
        LayoutElement size = button.gameObject.AddComponent<LayoutElement>();
        size.preferredWidth = 120f;
        size.preferredHeight = 36f;
    }

    // Nel visore la dissolvenza è un riquadro nero attaccato alla camera, a 20 cm dagli occhi,
    // disegnato sopra a tutto (anche sopra il pannello e i pallini di Ergo Vision).
    void BuildVrFade(Camera cam, int uiLayer)
    {
        if (cam == null) return;
        GameObject go = new GameObject("Dissolvenza visore", typeof(RectTransform));
        go.transform.SetParent(cam.transform, false);
        Canvas c = go.AddComponent<Canvas>();
        c.renderMode = RenderMode.WorldSpace;
        c.sortingOrder = 30000;
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(1000f, 1000f);
        rt.localPosition = new Vector3(0f, 0f, 0.2f);
        rt.localRotation = Quaternion.identity;
        rt.localScale = Vector3.one * 0.004f;   // 4 x 4 metri: copre tutta la vista

        fadeImage = AddFullImage(go.transform, "Nero", Color.black);
        Material m = new Material(Graphic.defaultGraphicMaterial);
        m.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        fadeImage.material = m;
        if (uiLayer >= 0) SetLayer(go.transform, uiLayer);
    }

    // Vero se il pannello è nella scena (modalità visore).
    public bool IsVR { get { return isVR; } }

    // Larghezza del pannello nel visore, in metri.
    public float VrPanelWidth { get { return panelWidth * vrScale; } }

    // Nel visore sposta il pannello in un altro punto, per esempio durante il confronto prima/dopo.
    public void MoveVrPanel(Vector3 position)
    {
        if (!built || !isVR || canvas == null) return;
        canvas.transform.position = position;
    }

    // Nel visore riporta il pannello nella sua posizione normale: Vr Position, oppure il punto
    // in cui chi gioca l'ha spostato.
    public void ResetVrPanel()
    {
        if (!built || !isVR || canvas == null) return;
        canvas.transform.position = vrHome;
    }

    // Nel visore: chi gioca ha spostato il pannello; quel punto diventa la sua posizione normale
    // (ci torna anche dopo il confronto prima/dopo).
    public void SetVrPanelHome(Vector3 position)
    {
        if (!built || !isVR || canvas == null) return;
        vrHome = position;
        canvas.transform.position = position;
    }

    // Il pannello si aggiorna dopo tutti gli altri script, così mostra la fase giusta già in questo
    // fotogramma (e la dissolvenza copre subito i salti di postazione e di camera).
    void LateUpdate()
    {
        if (!built) return;
        Refresh(false);
        UpdateFades();

        if (!isVR)
        {
            FitPcCamera();
            return;
        }

        // Nel visore il pannello si gira verso chi guarda (solo in orizzontale).
        if (!faceViewer || viewer == null) return;
        Vector3 dir = canvas.transform.position - viewer.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f) canvas.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
    }

    // Su PC la scena occupa esattamente lo spazio lasciato libero dal pannello, qualunque sia
    // la dimensione della finestra: così non restano strisce che nessuna camera ridisegna.
    void FitPcCamera()
    {
        if (pcCamera == null || Screen.width <= 0) return;
        float panelPixels = content.rect.width * canvas.scaleFactor;
        float width = 1f - (panelPixels - 2f) / Screen.width;   // 2 pixel di sovrapposizione
        pcCamera.rect = new Rect(0f, 0f, Mathf.Clamp(width, 0.3f, 1f), 1f);
    }

    void Press(int i)
    {
        if (flow == null) return;
        bool end = flow.state == GameFlow.State.End;
        // Il file si chiude prima di ripartire, così l'ultima riga ha ancora la postazione finale.
        if (end && telemetria != null) telemetria.ChiudiSessione(i == 0 ? "Ricomincia" : "Uscita dal gioco");
        flow.PressButton(i);
        if (end && i == 0) NewSession();
    }

    // Ricomincia alla fine: con la telemetria attiva è un nuovo partecipante, quindi si chiude il file
    // e si riparte dalla schermata dei dati e da quella iniziale; senza telemetria si va alla scelta, come prima.
    void NewSession()
    {
        if (telemetria == null || !telemetria.attiva || dataBlock == null) return;
        telemetria.ChiudiSessione("Ricomincia");
        dataCode = "";
        dataCond = "";
        dataPreviewKey = null;
        if (dataCondList != null) dataCondList.SetActive(false);
        showData = true;
        showIntro = introBlock != null;
        showTutorial = introBlock == null && tutorialBlock != null;
        tutorialPage = 0;
        tutorialShownPage = -1;
    }

    // Inizia nella schermata iniziale: parte il tutorial dalla prima pagina, se c'è; se no la scelta della persona.
    void StartFromIntro()
    {
        showIntro = false;
        if (tutorialBlock != null)
        {
            showTutorial = true;
            tutorialPage = 0;
            tutorialShownPage = -1;
        }
    }

    void SelectActivity(int i)
    {
        if (activities != null) activities.Select(i);
    }

    void Submit()
    {
        if (activities != null) activities.Submit();
    }

    void ToggleVision()
    {
        if (ergoVision != null) ergoVision.Toggle();
    }

    void ToggleLamp()
    {
        if (lamp != null) lamp.Toggle();
    }

    // Include o esclude i colori della valutazione per tutto il gioco.
    void ToggleColors()
    {
        ErgoEvaluator.ColorsOn = !ErgoEvaluator.ColorsOn;
        evaluationColors = ErgoEvaluator.ColorsOn;
    }

    bool IsArmed(string what)
    {
        return armed == what && Time.unscaledTime < armedUntil;
    }

    void Arm(string what)
    {
        armed = what;
        armedUntil = Time.unscaledTime + ConfirmSeconds;
    }

    // Primo clic: chiede conferma. Secondo clic entro qualche secondo: esce dal gioco.
    void PressQuit()
    {
        if (!IsArmed("esci")) { Arm("esci"); return; }
        armed = "";
        if (telemetria != null) telemetria.ChiudiSessione("Uscita dal gioco");
        if (flow != null) flow.QuitGame();
    }

    // Primo clic: chiede conferma. Secondo clic: passa all'altra persona, che riparte da capo.
    void PressSwitch()
    {
        if (flow == null || !flow.CanSwitchPerson) return;
        if (!IsArmed("cambia")) { Arm("cambia"); return; }
        armed = "";
        // Ergo Vision spenta prima del cambio, così il manichino riprende i colori giusti.
        if (ergoVision != null && ergoVision.IsOn) ergoVision.SetOn(false);
        flow.SwitchPerson();
        // La nuova persona compare dal nero, come a ogni cambio di fase.
        StartViewFade(0.2f, 0.5f);
        StartContentFade();
    }

    void Refresh(bool force)
    {
        if (flow == null) return;

        bool changed = false;
        if (!stateKnown)
        {
            stateKnown = true;
            lastState = flow.state;
        }
        else if (flow.state != lastState)
        {
            // Nuova fase: la scena riparte dal nero.
            lastState = flow.state;
            // Alla scelta si torna solo con Ricomincia, che decide da sé se rimostrare dati e schermata iniziale.
            if (flow.state != GameFlow.State.Selection)
            {
                showIntro = false;
                showData = false;
                showTutorial = false;
            }
            changed = true;
            StartViewFade(0.2f, 0.5f);
        }

        ResultSound();

        int mode = flow.InComparison ? 2 : (flow.IsPlaying ? 1 : 0);
        if (mode == 0 && showData) mode = 4;
        else if (mode == 0 && showIntro) mode = 3;
        else if (mode == 0 && showTutorial) mode = 5;
        if (force || mode != lastMode)
        {
            ShowSection(mode);
            changed = true;
        }
        lastMode = mode;
        if (changed)
        {
            StartContentFade();
            armed = "";
        }
        RefreshCommands();

        if (mode == 1) RefreshGame();
        else if (mode == 2) RefreshComparison();
        else if (mode == 0) RefreshScreen();
        else if (mode == 3) RefreshIntroOptions();
        else if (mode == 4) RefreshDataScreen();
        else if (mode == 5) RefreshTutorial();
    }

    // Esci dal gioco e Passa a: grigi, rossi mentre aspettano la conferma.
    void RefreshCommands()
    {
        if (armed.Length > 0 && Time.unscaledTime >= armedUntil) armed = "";

        // Alla fine "Esci dal gioco" c'è già (pulsante B, senza conferma: non c'è niente da perdere).
        SetActive(cornerQuit, flow.state != GameFlow.State.End);
        bool quitArmed = armed == "esci";
        for (int i = 0; i < quitTexts.Count; i++)
        {
            SetText(quitTexts[i], quitArmed ? "Conferma: esci" : "Esci dal gioco");
            quitImages[i].color = quitArmed ? failColor : secondaryColor;
        }

        if (switchButton != null)
        {
            // Solo durante la prima persona, finché non l'hai completata: una persona completata resta tale.
            bool canSwitch = flow.IsPlaying && flow.CanSwitchPerson;
            SetActive(switchButton.gameObject, canSwitch);
            if (canSwitch)
            {
                bool switchArmed = armed == "cambia";
                SetText(switchText, (switchArmed ? "Conferma: passa a " : "Passa a ") + flow.OtherPersonName);
                switchImage.color = switchArmed ? failColor : secondaryColor;
            }
        }
    }

    // Pulsanti della schermata iniziale: lampada (grigia da spenta, ambra da accesa) e colori
    // della valutazione (blu se inclusi, grigi se esclusi); il passo 2 cambia con i colori.
    void RefreshIntroOptions()
    {
        if (lampButton != null && lamp != null)
        {
            bool lit = lamp.IsOn;
            SetText(lampText, lit ? "Accesa" : "Spenta");
            lampImage.color = lit ? lampColor : secondaryColor;
        }
        bool colors = ErgoEvaluator.ColorsOn;
        if (colorsButton != null)
        {
            SetText(colorsText, colors ? "Inclusi" : "Esclusi");
            colorsImage.color = colors ? accentColor : secondaryColor;
        }
        int shown = colors ? 1 : 0;
        if (introColorsStep != null && introColorsShown != shown)
        {
            introColorsStep.text = ColorsStepText();
            introColorsShown = shown;
        }
    }

    // 0 = schermata (scelta, obiettivo raggiunto, fine), 1 = missione, 2 = confronto prima/dopo,
    // 3 = schermata iniziale, 4 = dati della sessione, 5 = tutorial.
    void ShowSection(int mode)
    {
        bool centered = mode == 0 || mode == 3 || mode == 4 || mode == 5;
        SetActive(spacerTop, centered);
        SetActive(spacerBottom, centered);
        if (introBlock != null) SetActive(introBlock, mode == 3);
        if (dataBlock != null) SetActive(dataBlock, mode == 4);
        if (tutorialBlock != null) SetActive(tutorialBlock, mode == 5);
        SetActive(screenBlock, mode == 0);
        foreach (GameObject g in gameItems) g.SetActive(mode == 1);
        if (mode != 1) foreach (Text t in evalLines) t.gameObject.SetActive(false);
        comparisonBlock.SetActive(mode == 2);
    }

    // Accordo quando Invia postura finisce con la postura ottima (tutte le voci verdi).
    // Con la postura corretta (qualche voce gialla) o con una voce rossa non suona niente.
    void ResultSound()
    {
        if (activities == null) return;
        bool checking = activities.Checking;
        if (checking && !wasChecking) checkedActivity = activities.CurrentIndex;
        if (!checking && wasChecking && sound && uiSounds != null
            && activities.Kind == ActivityManager.MessageKind.Good && activities.IsExcellent(checkedActivity))
            uiSounds.Excellent();
        wasChecking = checking;
    }

    void PlayClick()
    {
        if (sound && uiSounds != null) uiSounds.Click();
    }

    // ---------- Dissolvenze ----------

    void StartContentFade()
    {
        if (!fades || contentGroup == null) return;
        contentFade = 0f;
        contentGroup.alpha = 0f;
    }

    // La scena diventa nera, resta nera per "hold" secondi e poi ricompare in "seconds" secondi.
    void StartViewFade(float hold, float seconds)
    {
        if (!fades || fadeImage == null) return;
        viewFade = 1f;
        viewHold = hold;
        viewSeconds = Mathf.Max(0.05f, seconds);
    }

    void UpdateFades()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);

        if (contentFade < 1f && contentGroup != null)
        {
            contentFade = Mathf.MoveTowards(contentFade, 1f, dt / ContentFadeSeconds);
            contentGroup.alpha = Smooth(contentFade);
        }

        if (fadeImage == null) return;
        if (viewHold > 0f) viewHold -= dt;
        else if (viewFade > 0f) viewFade = Mathf.MoveTowards(viewFade, 0f, dt / viewSeconds);

        bool visible = viewFade > 0.001f;
        if (fadeImage.enabled != visible) fadeImage.enabled = visible;
        if (visible) fadeImage.color = new Color(0f, 0f, 0f, Smooth(viewFade));
    }

    static float Smooth(float x)
    {
        return x * x * (3f - 2f * x);
    }

    // ---------- Aggiornamento delle sezioni ----------

    // Confronto prima/dopo: le due postazioni affiancate nella scena, qui le misure voce per voce.
    void RefreshComparison()
    {
        SetText(compTitle, Colorize(flow.ScreenTitle()));
        SetText(compText, flow.ScreenText());
        SetText(compContinueText, flow.ButtonLabel(0));

        if (activities != null && compActivityTexts != null)
        {
            int current = activities.CurrentIndex;
            for (int i = 0; i < compActivityTexts.Length; i++)
            {
                bool selected = i == current;
                SetText(compActivityTexts[i], activities.Name(i));
                compActivityTexts[i].fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
                compActivityImages[i].color = selected ? accentColor : trackColor;
                compActivityOutlines[i].enabled = selected;
            }
            SetText(compSubtitle, $"Confronto: {activities.Name(current)}");
        }

        int n = 0;
        if (comparison != null && comparison.Active)
        {
            SetText(compSummary, comparison.Summary);
            foreach (BeforeAfterComparison.Row r in comparison.Rows)
            {
                if (n >= compRows.Count) break;
                SetActive(compRows[n].gameObject, true);
                SetText(compRows[n], r.text);
                compRows[n].color = r.color;
                n++;
            }
        }
        else
        {
            SetText(compSummary, "");
        }
        for (int i = n; i < compRows.Count; i++) SetActive(compRows[i].gameObject, false);
    }

    void RefreshScreen()
    {
        SetText(screenTitle, flow.ScreenTitle());
        string text = flow.ScreenText();
        SetText(screenText, text);
        SetActive(screenCard, text.Length > 0);

        string a = flow.ButtonLabel(0);
        string b = flow.ButtonLabel(1);
        SetText(buttonAText, a);
        SetText(buttonBText, b);
        SetActive(buttonA.gameObject, a.Length > 0);
        SetActive(buttonB.gameObject, b.Length > 0);

        // Nella scelta ogni pulsante ha il colore del manichino della sua persona;
        // alla fine "Esci dal gioco" è grigio, meno in vista di "Ricomincia".
        bool selection = flow.state == GameFlow.State.Selection;
        buttonAImage.color = selection ? ChoiceColor(0) : accentColor;
        buttonBImage.color = selection ? ChoiceColor(1) : (flow.state == GameFlow.State.End ? secondaryColor : accentColor);
    }

    void RefreshGame()
    {
        SetText(header, Colorize(flow.HudText()));
        bool checking = activities != null && activities.Checking;

        if (activities != null) RefreshActivities(checking);
        RefreshAdjustments(checking);
        RefreshEvaluation();
    }

    // Pulsanti delle attività, riga degli esiti e pulsante Invia postura.
    void RefreshActivities(bool checking)
    {
        int current = activities.CurrentIndex;
        for (int i = 0; i < activityTexts.Length; i++)
        {
            bool ok = activities.IsVerified(i);
            bool selected = i == current;
            // verde = confermata, rosso = ultimo invio non riuscito, grigio = da confermare;
            // con i colori esclusi sempre grigio (l'esito resta scritto sotto il nome).
            Color c = ok ? activeColor : (activities.IsFailed(i) ? failColor : trackColor);
            if (!ErgoEvaluator.ColorsOn) c = trackColor;

            // Confermata: sotto il nome, l'esito (corretta con qualche voce gialla, ottima con tutte verdi).
            string verdict = activities.IsExcellent(i) ? "ottima" : "corretta";
            SetText(activityTexts[i], ok ? $"{activities.Name(i)}\n<size=15>{verdict}</size>" : activities.Name(i));
            activityTexts[i].fontStyle = selected ? FontStyle.Bold : FontStyle.Normal;
            activityImages[i].color = c;
            activityOutlines[i].enabled = selected;
            activityButtons[i].interactable = !checking;
        }

        string status;
        Color statusColor = Color.white;
        if (checking)
            status = "Controllo della postura...";
        else if (activities.Message.Length > 0)
        {
            status = activities.Message;
            if (activities.Kind == ActivityManager.MessageKind.Good) statusColor = ErgoEvaluator.StatusColor(ErgoEvaluator.Status.Ok);
            else if (activities.Kind == ActivityManager.MessageKind.Bad) statusColor = ErgoEvaluator.ColorsOn ? badTextColor : Color.white;
        }
        else
            status = ErgoEvaluator.ColorsOn
                ? "Sistema la postazione seguendo i suggerimenti, poi premi Invia postura: senza voci rosse la postura è corretta, con tutte le voci verdi è ottima."
                : "Sistema la postazione seguendo i suggerimenti, poi premi Invia postura: senza voci critiche la postura è corretta, con tutte le voci a posto è ottima.";
        SetText(activityStatus, status);
        activityStatus.color = statusColor;

        if (submitButton != null)
        {
            bool done = activities.IsVerified(current);
            string result = activities.IsExcellent(current) ? "postura ottima" : "postura corretta";
            string label = checking ? "Controllo..." : (done ? $"{activities.Name(current)}: {result}" : $"Invia postura: {activities.Name(current)}");
            SetText(submitText, label);
            submitButton.interactable = !checking && !done && !activities.AllVerified;
        }
    }

    // Regolazioni: etichette e cursori allineati ai valori reali (fermi durante il controllo).
    void RefreshAdjustments(bool checking)
    {
        float seatBase = measures != null ? measures.seatTopBase : 0.475f;
        float deskBase = measures != null ? measures.deskTopBase : 0.74f;
        float edgeZ = measures != null ? measures.deskEdgeZ : 1.65f;
        float halfDepth = measures != null ? measures.keyboardHalfDepth : 0.075f;

        foreach (SliderRow r in sliderRows) r.slider.interactable = !checking;

        if (chairRow != null)
        {
            float off = workstation.ChairHeightOffset;
            SetText(chairRow.label, $"Sedia: {(seatBase + off) * 100f:F0} cm");
            chairRow.slider.SetValueWithoutNotify(off);
        }
        if (deskRow != null)
        {
            bool adjustable = flow.deskAdjustable;
            float off = desk.DeskHeightOffset;
            float cm = (deskBase + off) * 100f;
            SetText(deskRow.label, adjustable ? $"Scrivania: {cm:F0} cm" : $"Scrivania: {cm:F0} cm (fissa)");
            SetActive(deskRow.slider.gameObject, adjustable);
            deskRow.slider.SetValueWithoutNotify(off);
        }
        if (keyboardRow != null)
        {
            float z = workstation.KeyboardZ;
            SetText(keyboardRow.label, $"Tastiera dal bordo: {(z - halfDepth - edgeZ) * 100f:F0} cm");
            keyboardRow.slider.SetValueWithoutNotify(z);
        }
        if (mouseRow != null)
        {
            SetText(mouseRow.label, $"Mouse dalla tastiera: {mouseAdjuster.GapCm:F0} cm");
            mouseRow.slider.SetValueWithoutNotify(mouseAdjuster.Gap);
        }
        if (monitorHeightRow != null)
        {
            // Cursore a sinistra = monitor più basso, a destra = più alto.
            SetText(monitorHeightRow.label, "Abbassa / alza monitor");
            monitorHeightRow.slider.SetValueWithoutNotify(monitor.HeightOffset);
            // Cursore a sinistra = monitor più vicino, a destra = più lontano.
            SetText(monitorDepthRow.label, "Avvicina / allontana monitor");
            monitorDepthRow.slider.SetValueWithoutNotify(monitor.DepthOffset);
        }
        if (footrestButton != null)
        {
            bool on = footrest.IsOn;
            SetText(footrestText, on ? $"Poggiapiedi: sì ({footrest.HeightCm:F0} cm), premi per toglierlo" : "Poggiapiedi: no, premi per aggiungerlo");
            footrestImage.color = on ? activeColor : accentColor;
            footrestButton.interactable = !checking;
        }
        if (visionButton != null)
        {
            bool vision = ergoVision.IsOn;
            SetText(visionText, vision ? "Ergo Vision accesa: premi per spegnerla" : "Ergo Vision: analizza la postura");
            visionImage.color = vision ? visionColor : accentColor;
        }
    }

    // Valutazione dell'attività in corso: prima le voci critiche, poi quelle da tenere d'occhio,
    // ognuna con il suo suggerimento, e infine in una riga sola le voci a posto.
    // La riga finale dell'obiettivo non si mostra: l'esito arriva con Invia postura.
    void RefreshEvaluation()
    {
        SetText(evalTitle, activities != null
            ? $"Valutazione: {activities.Name(activities.CurrentIndex)} (valori provvisori)"
            : "Valutazione (valori provvisori)");

        List<ErgoEvaluator.ReportLine> lines = evaluator != null ? evaluator.Lines : null;
        int n = 0;
        if (lines != null)
        {
            foreach (ErgoEvaluator.ReportLine l in lines)
                if (l.label != null && l.status == ErgoEvaluator.Status.Critical) WriteLine(ref n, l.text, l.color);
            foreach (ErgoEvaluator.ReportLine l in lines)
                if (l.label != null && l.status == ErgoEvaluator.Status.Attention) WriteLine(ref n, l.text, l.color);

            string fine = "";
            foreach (ErgoEvaluator.ReportLine l in lines)
            {
                if (l.label == null || l.label.Length == 0 || l.status != ErgoEvaluator.Status.Ok) continue;
                string word = char.ToLower(l.label[0]) + l.label.Substring(1);
                fine = fine.Length == 0 ? word : fine + ", " + word;
            }
            if (fine.Length > 0) WriteLine(ref n, "A posto: " + fine + ".", ErgoEvaluator.StatusColor(ErgoEvaluator.Status.Ok));
        }
        for (int i = n; i < evalLines.Count; i++) SetActive(evalLines[i].gameObject, false);
    }

    void WriteLine(ref int n, string text, Color color)
    {
        if (n >= evalLines.Count) return;
        SetActive(evalLines[n].gameObject, true);
        SetText(evalLines[n], text);
        evalLines[n].color = color;
        n++;
    }

    // ---------- Colori delle persone ----------

    // Colore del pulsante per scegliere una persona: il colore del suo manichino,
    // scurito quanto basta perché la scritta bianca si legga bene.
    Color ChoiceColor(int i)
    {
        if (flow.profiles == null || i >= flow.profiles.Length || flow.profiles[i] == null) return accentColor;
        Color c = flow.profiles[i].bodyColor;
        c.a = 1f;
        float lum = Luminance(c);
        if (lum < 0.08f) return accentColor;
        if (lum > 0.36f)
        {
            float k = 0.36f / lum;
            c = new Color(c.r * k, c.g * k, c.b * k, 1f);
        }
        return c;
    }

    // Nel testo, il nome della persona prende il colore del suo manichino (schiarito se è scuro).
    string Colorize(string text)
    {
        if (string.IsNullOrEmpty(text) || flow.profiles == null) return text;
        if (text == colorIn) return colorOut;
        string result = text;
        foreach (CharacterProfile p in flow.profiles)
        {
            if (p == null || string.IsNullOrEmpty(p.displayName) || !text.Contains(p.displayName)) continue;
            Color c = p.bodyColor;
            c.a = 1f;
            if (Luminance(c) < 0.45f) c = Color.Lerp(c, Color.white, 0.4f);
            result = text.Replace(p.displayName, $"<color=#{ColorUtility.ToHtmlStringRGB(c)}>{p.displayName}</color>");
            break;
        }
        colorIn = text;
        colorOut = result;
        return result;
    }

    static string Colored(string word, ErgoEvaluator.Status status)
    {
        return $"<color=#{ColorUtility.ToHtmlStringRGB(ErgoEvaluator.StatusColor(status))}>{word}</color>";
    }

    static float Luminance(Color c)
    {
        return 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;
    }

    // ---------- Costruzione degli elementi ----------

    // Riga con un pulsante per ogni attività (Lettura, Digitazione, Mouse).
    GameObject AddActivityRow(Transform parent, out Button[] buttons, out Text[] texts, out Image[] images, out Outline[] outlines)
    {
        GameObject row = new GameObject("Attivita", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        row.transform.SetParent(parent, false);
        HorizontalLayoutGroup h = row.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 8f;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = true;
        h.childForceExpandHeight = true;
        LayoutElement rowSize = row.AddComponent<LayoutElement>();
        rowSize.preferredHeight = 52f;
        rowSize.flexibleHeight = 0f;   // la riga non si allunga per riempire il pannello

        int n = activities.Count;
        buttons = new Button[n];
        texts = new Text[n];
        images = new Image[n];
        outlines = new Outline[n];
        for (int i = 0; i < n; i++)
        {
            int index = i;
            buttons[i] = AddButton(row.transform, out texts[i], () => SelectActivity(index), 0f, 19);
            images[i] = buttons[i].GetComponent<Image>();
            outlines[i] = buttons[i].gameObject.AddComponent<Outline>();
            outlines[i].effectColor = Color.white;
            outlines[i].effectDistance = new Vector2(3f, -3f);
        }
        return row;
    }

    Text AddText(Transform parent, string value, int size, FontStyle style, TextAnchor align, float height)
    {
        GameObject go = new GameObject("Testo", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        Text t = go.GetComponent<Text>();
        t.font = font;
        t.fontSize = size;
        t.fontStyle = style;
        t.alignment = align;
        t.color = Color.white;
        t.horizontalOverflow = HorizontalWrapMode.Wrap;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        t.text = value;
        if (height > 0f) go.AddComponent<LayoutElement>().preferredHeight = height;
        return t;
    }

    // height = 0: l'altezza la decide il contenitore (per esempio la riga delle attività).
    Button AddButton(Transform parent, out Text label, UnityAction onClick, float height, int fontSize)
    {
        GameObject go = new GameObject("Pulsante", typeof(RectTransform), typeof(Image), typeof(Button));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        SetRounded(img, 2f);   // angoli di 12 pixel
        img.color = accentColor;
        if (height > 0f) go.AddComponent<LayoutElement>().preferredHeight = height;

        Button b = go.GetComponent<Button>();
        b.targetGraphic = img;
        b.colors = ButtonColors();
        b.onClick.AddListener(PlayClick);
        b.onClick.AddListener(onClick);

        label = AddText(go.transform, "", fontSize, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        RectTransform lr = label.rectTransform;
        lr.anchorMin = Vector2.zero;
        lr.anchorMax = Vector2.one;
        lr.offsetMin = new Vector2(8f, 0f);
        lr.offsetMax = new Vector2(-8f, 0f);
        return b;
    }

    // Il pulsante si illumina sotto il puntatore (mouse o raggio del controller) e si scurisce quando lo premi.
    static ColorBlock ButtonColors()
    {
        ColorBlock c = ColorBlock.defaultColorBlock;
        c.normalColor = new Color(0.86f, 0.86f, 0.86f, 1f);
        c.highlightedColor = Color.white;
        c.pressedColor = new Color(0.7f, 0.7f, 0.7f, 1f);
        c.selectedColor = c.normalColor;
        c.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.55f);
        c.colorMultiplier = 1.16f;   // 0.86 x 1.16 = colore normale; sotto il puntatore il 16% più chiaro
        c.fadeDuration = 0.08f;
        return c;
    }

    // La manopola dei cursori diventa azzurrina sotto il puntatore.
    static ColorBlock SliderColors()
    {
        ColorBlock c = ColorBlock.defaultColorBlock;
        c.normalColor = Color.white;
        c.highlightedColor = new Color(0.82f, 0.9f, 1f, 1f);
        c.pressedColor = new Color(0.7f, 0.82f, 1f, 1f);
        c.selectedColor = Color.white;
        c.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
        c.fadeDuration = 0.08f;
        return c;
    }

    // Riga di regolazione: etichetta a sinistra, cursore a destra.
    SliderRow AddSliderRow(Transform parent, float min, float max, UnityAction<float> onChange)
    {
        SliderRow row = new SliderRow();
        row.root = new GameObject("Regolazione", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        row.root.transform.SetParent(parent, false);
        HorizontalLayoutGroup h = row.root.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 10f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = true;
        LayoutElement rowSize = row.root.AddComponent<LayoutElement>();
        rowSize.preferredHeight = 34f;
        rowSize.flexibleHeight = 0f;   // la riga non si allunga per riempire il pannello

        row.label = AddText(row.root.transform, "", 18, FontStyle.Normal, TextAnchor.MiddleLeft, 0f);
        row.label.verticalOverflow = VerticalWrapMode.Truncate;
        row.label.resizeTextForBestFit = true;   // se il testo non entra nella riga, rimpicciolisce
        row.label.resizeTextMinSize = 12;
        row.label.resizeTextMaxSize = 18;
        LayoutElement labelSize = row.label.gameObject.AddComponent<LayoutElement>();
        labelSize.preferredWidth = 320f;
        labelSize.flexibleWidth = 0f;

        GameObject sliderGO = DefaultControls.CreateSlider(new DefaultControls.Resources());
        sliderGO.transform.SetParent(row.root.transform, false);
        LayoutElement sliderSize = sliderGO.AddComponent<LayoutElement>();
        sliderSize.minWidth = 120f;
        sliderSize.flexibleWidth = 1f;

        row.slider = sliderGO.GetComponent<Slider>();
        row.slider.minValue = min;
        row.slider.maxValue = max;
        row.slider.onValueChanged.AddListener(onChange);
        row.slider.colors = SliderColors();

        // Binario sottile con le estremità arrotondate (10 pixel di altezza su 34).
        Transform bg = sliderGO.transform.Find("Background");
        if (bg != null)
        {
            RectTransform br = (RectTransform)bg;
            br.anchorMin = new Vector2(0f, 0.35f);
            br.anchorMax = new Vector2(1f, 0.65f);
            Image bi = bg.GetComponent<Image>();
            SetRounded(bi, 4.8f);
            bi.color = trackColor;
        }
        Transform fillArea = sliderGO.transform.Find("Fill Area");
        if (fillArea != null)
        {
            RectTransform fr = (RectTransform)fillArea;
            fr.anchorMin = new Vector2(0f, 0.35f);
            fr.anchorMax = new Vector2(1f, 0.65f);
        }
        if (row.slider.fillRect != null)
        {
            Image fi = row.slider.fillRect.GetComponent<Image>();
            SetRounded(fi, 4.8f);
            fi.color = accentColor;
        }
        // Manopola rotonda bianca con una piccola ombra.
        if (row.slider.handleRect != null)
        {
            Image hi = row.slider.handleRect.GetComponent<Image>();
            hi.sprite = circle;
            hi.type = Image.Type.Simple;
            hi.preserveAspect = true;
            hi.color = Color.white;
            row.slider.handleRect.sizeDelta = new Vector2(26f, -8f);
            UnityEngine.UI.Shadow shadow = row.slider.handleRect.gameObject.AddComponent<UnityEngine.UI.Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
            shadow.effectDistance = new Vector2(0f, -2f);
        }

        sliderRows.Add(row);
        return row;
    }

    // Contenitore verticale senza sfondo: gli elementi uno sotto l'altro, larghi quanto il pannello.
    GameObject AddBlock(Transform parent, string name, float spacing)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup));
        go.transform.SetParent(parent, false);
        SetupColumn(go.GetComponent<VerticalLayoutGroup>(), 0, spacing);
        return go;
    }

    // Riquadro con sfondo più chiaro e angoli arrotondati.
    GameObject AddCard(Transform parent, int padding, float spacing)
    {
        GameObject go = new GameObject("Riquadro", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        SetRounded(img, 1.5f);   // angoli di 16 pixel
        img.color = cardColor;
        img.raycastTarget = false;
        SetupColumn(go.GetComponent<VerticalLayoutGroup>(), padding, spacing);
        return go;
    }

    static void SetupColumn(VerticalLayoutGroup v, int padding, float spacing)
    {
        v.padding = new RectOffset(padding, padding, padding, padding);
        v.spacing = spacing;
        v.childAlignment = TextAnchor.UpperCenter;
        v.childControlWidth = true;
        v.childControlHeight = true;
        v.childForceExpandWidth = true;
        v.childForceExpandHeight = false;
    }

    // Spazio elastico: uno sopra e uno sotto centrano in verticale quello che c'è in mezzo.
    GameObject AddSpacer(Transform parent)
    {
        GameObject go = new GameObject("Spazio", typeof(RectTransform), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        LayoutElement le = go.GetComponent<LayoutElement>();
        le.minHeight = 0f;
        le.preferredHeight = 0f;
        le.flexibleHeight = 1f;
        return go;
    }

    // Passo della schermata iniziale: numero in un cerchio colorato e testo accanto.
    Text AddStep(Transform parent, int number, string text)
    {
        GameObject row = new GameObject("Passo", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        row.transform.SetParent(parent, false);
        HorizontalLayoutGroup h = row.GetComponent<HorizontalLayoutGroup>();
        h.spacing = 14f;
        h.childAlignment = TextAnchor.MiddleLeft;
        h.childControlWidth = true;
        h.childControlHeight = true;
        h.childForceExpandWidth = false;
        h.childForceExpandHeight = false;

        GameObject badge = new GameObject("Numero", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
        badge.transform.SetParent(row.transform, false);
        Image bi = badge.GetComponent<Image>();
        bi.sprite = circle;
        bi.preserveAspect = true;
        bi.color = accentColor;
        bi.raycastTarget = false;
        LayoutElement bs = badge.GetComponent<LayoutElement>();
        bs.minWidth = 34f;
        bs.preferredWidth = 34f;
        bs.preferredHeight = 34f;
        bs.flexibleWidth = 0f;
        Text n = AddText(badge.transform, number.ToString(), 18, FontStyle.Bold, TextAnchor.MiddleCenter, 0f);
        Stretch(n.rectTransform);

        Text t = AddText(row.transform, text, 19, FontStyle.Normal, TextAnchor.MiddleLeft, 0f);
        t.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        return t;
    }

    // Immagine che riempie tutto il genitore (non intercetta i clic).
    Image AddFullImage(Transform parent, string name, Color color)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        Image img = go.GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        Stretch(img.rectTransform);
        return img;
    }

    // Angoli arrotondati: multiplier 1 = raggio 24 pixel, 2 = 12 pixel, e così via.
    void SetRounded(Image img, float multiplier)
    {
        img.sprite = rounded;
        img.type = Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = multiplier;
    }

    void PlaceRightColumn(RectTransform r)
    {
        r.anchorMin = new Vector2(1f, 0f);
        r.anchorMax = new Vector2(1f, 1f);
        r.pivot = new Vector2(1f, 0.5f);
        r.sizeDelta = new Vector2(panelWidth, 0f);
        r.anchoredPosition = Vector2.zero;
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = Vector2.zero;
        r.offsetMax = Vector2.zero;
    }

    // Rettangolo bianco con angoli arrotondati (raggio in pixel) e bordo morbido, colorato poi dall'Image.
    // Con raggio = metà del lato è un cerchio. Il bordo del ritaglio (border) è il raggio:
    // così gli angoli restano tondi qualunque sia la dimensione del pulsante.
    static Sprite MakeRoundedSprite(int size, int radius)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.filterMode = FilterMode.Bilinear;
        Color32[] px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;
                float a = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();
        return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
    }

    static void SetText(Text t, string value)
    {
        if (t != null && t.text != value) t.text = value;
    }

    static void SetActive(GameObject g, bool on)
    {
        if (g != null && g.activeSelf != on) g.SetActive(on);
    }

    static void SetLayer(Transform t, int layer)
    {
        t.gameObject.layer = layer;
        foreach (Transform child in t) SetLayer(child, layer);
    }
}