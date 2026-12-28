using System.Collections.Generic;
using UnityEngine;

// Le tre attività al computer: lettura al monitor, digitazione e uso del mouse.
// Per ogni attività cambia la posizione delle mani del manichino (Mannequin IK)
// e le voci valutate (Ergo Evaluator):
//  - Lettura: mani appoggiate sul piano; non si valutano spalla, gomito, tastiera e mouse;
//  - Digitazione: mani sulla tastiera; si valutano le braccia e la tastiera;
//  - Mouse: mano destra sul mouse; si valutano le braccia e il mouse.
// Il giocatore sistema la postazione seguendo i suggerimenti e, quando gli sembra a posto,
// preme "Invia postura": dopo un breve controllo arriva l'esito per l'attività in corso.
// Il controllo dura almeno Check Seconds; se una regolazione o l'attività sono appena cambiate,
// aspetta anche che gli angoli (filtrati dall'Angle Calculator) si assestino.
// Un'attività confermata resta valida finché non cambia una regolazione che conta per lei
// (per esempio spostare il mouse non cambia la lettura). La persona è a posto quando
// tutte e tre le attività sono confermate con le stesse regolazioni.
// Va messo su GameManager. I riferimenti lasciati vuoti vengono cercati nella scena.
public class ActivityManager : MonoBehaviour
{
    public enum Activity { Reading, Typing, Mouse }

    // Tipo di messaggio dell'ultimo invio, per il colore nel pannello.
    public enum MessageKind { Info, Good, Bad }

    [Header("Riferimenti (se vuoti, vengono cercati nella scena)")]
    public ErgoEvaluator evaluator;
    public MannequinIK hands;
    public WorkstationAdjuster workstation;
    public DeskAdjuster desk;
    public MonitorAdjuster monitor;
    public FootrestController footrest;
    public MouseAdjuster mouseAdjuster;

    [Header("Invio della postura")]
    [Tooltip("Durata minima del controllo dopo Invia postura. Se una regolazione o l'attività sono appena cambiate, il controllo aspetta anche che gli angoli si assestino (3 volte lo Smooth Time dell'Angle Calculator).")]
    public float checkSeconds = 1f;
    [Tooltip("Dopo un invio riuscito si passa subito alla prossima attività da confermare.")]
    public bool goToNextOnSuccess = true;

    [Header("Stato (sola lettura)")]
    public Activity current = Activity.Reading;
    [Tooltip("Attivo durante le missioni: lo imposta GameFlow.")]
    public bool running;

    static readonly string[] names = { "Lettura", "Digitazione", "Mouse" };
    static readonly string[] withArticle = { "la lettura", "la digitazione", "l'uso del mouse" };
    // Oggetto di ogni regolazione, per spiegare perché un'attività va confermata di nuovo.
    static readonly string[] settingObjects = { "la sedia", "la scrivania", "la tastiera", "il monitor", "il monitor", "il poggiapiedi", "il mouse" };

    // Regolazioni lette da ReadConfig: 0 sedia, 1 scrivania, 2 tastiera, 3 altezza monitor,
    // 4 distanza monitor, 5 poggiapiedi, 6 mouse. Per ogni attività: quali contano.
    static readonly bool[][] relevant =
    {
        new bool[] { true, true, false, true, true, true, false },  // Lettura: tastiera e mouse non contano
        new bool[] { true, true, true,  true, true, true, false },  // Digitazione: il mouse non conta
        new bool[] { true, true, true,  true, true, true, true  },  // Mouse: conta tutto (il mouse segue la tastiera)
    };

    const int Settings = 7;
    readonly bool[] confirmed = new bool[3];
    readonly int[][] confirmedConfig = { new int[Settings], new int[Settings], new int[Settings] };
    readonly bool[] failed = new bool[3];
    readonly bool[] excellent = new bool[3];   // confermata con tutte le voci verdi
    readonly int[][] failedConfig = { new int[Settings], new int[Settings], new int[Settings] };
    readonly int[] config = new int[Settings];
    readonly int[] latest = new int[Settings];

    readonly List<int> lostList = new List<int>();
    readonly List<string> words = new List<string>();
    bool checking;
    float checkTimer;
    float lastChange;   // momento dell'ultima regolazione o dell'ultimo cambio di attività
    int failedSubmits;
    string message = "";
    MessageKind messageKind = MessageKind.Info;

    public int Count { get { return names.Length; } }
    public int CurrentIndex { get { return (int)current; } }
    public string Name(int i) { return names[i]; }

    // Controllo in corso dopo "Invia postura".
    public bool Checking { get { return checking; } }
    // Invii non riusciti per la persona attuale (per il riepilogo).
    public int FailedSubmits { get { return failedSubmits; } }
    // Esito dell'ultimo invio o avviso sulle regolazioni cambiate; vuoto se non c'è niente da dire.
    public string Message { get { return message; } }
    public MessageKind Kind { get { return messageKind; } }

    // Confermata con le regolazioni attuali.
    public bool IsVerified(int i) { return confirmed[i] && SameFor(i, confirmedConfig[i], config); }
    // Ultimo invio non riuscito, e da allora non è cambiato niente che conti per questa attività.
    public bool IsFailed(int i) { return failed[i] && SameFor(i, failedConfig[i], config); }
    // Confermata con tutte le voci verdi: "postura ottima". Confermata con qualche voce gialla: "postura corretta".
    public bool IsExcellent(int i) { return IsVerified(i) && excellent[i]; }

    public int ExcellentCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < names.Length; i++) if (IsExcellent(i)) n++;
            return n;
        }
    }

    public int VerifiedCount
    {
        get
        {
            int n = 0;
            for (int i = 0; i < names.Length; i++) if (IsVerified(i)) n++;
            return n;
        }
    }

    public bool AllVerified { get { return VerifiedCount == names.Length; } }

    // Tempo perché gli angoli si assestino dopo un cambiamento: l'Angle Calculator li filtra con
    // costante di tempo Smooth Time e dopo 3 volte quel tempo sono al 95% del valore finale.
    float SettleSeconds
    {
        get { return evaluator != null && evaluator.angles != null ? 3f * evaluator.angles.smoothTime : 0f; }
    }

    void Awake()
    {
        if (evaluator == null) evaluator = FindAnyObjectByType<ErgoEvaluator>();
        if (hands == null) hands = FindAnyObjectByType<MannequinIK>();
        if (workstation == null) workstation = FindAnyObjectByType<WorkstationAdjuster>();
        if (desk == null) desk = FindAnyObjectByType<DeskAdjuster>();
        if (monitor == null) monitor = FindAnyObjectByType<MonitorAdjuster>();
        if (footrest == null) footrest = FindAnyObjectByType<FootrestController>();
        if (mouseAdjuster == null) mouseAdjuster = FindAnyObjectByType<MouseAdjuster>();

        if (evaluator == null || hands == null)
            Debug.LogWarning("ActivityManager: Ergo Evaluator o Mannequin IK non trovati nella scena.");
    }

    void Start()
    {
        Apply();
        ReadConfig(config);
    }

    // Nuova persona o nuova partita: conferme e invii azzerati, si riparte dalla lettura.
    public void ResetAll()
    {
        checking = false;
        for (int i = 0; i < names.Length; i++)
        {
            confirmed[i] = false;
            failed[i] = false;
            excellent[i] = false;
        }
        failedSubmits = 0;
        SetMessage("", MessageKind.Info);
        ReadConfig(config);
        SetActivity(Activity.Reading);
    }

    // Scelta di un'attività dal pannello.
    public void Select(int i)
    {
        if (checking || i < 0 || i >= names.Length || (int)current == i) return;
        SetMessage("", MessageKind.Info);
        SetActivity((Activity)i);
    }

    // Pulsante "Invia postura": controlla l'attività in corso.
    public void Submit()
    {
        if (checking || !running || IsVerified((int)current)) return;
        checking = true;
        checkTimer = 0f;
    }

    void SetActivity(Activity a)
    {
        current = a;
        Apply();
        lastChange = Time.time;   // le mani cambiano posizione: gli angoli devono assestarsi
        if (evaluator != null) evaluator.ResetObjective();
    }

    // Mani del manichino e voci da valutare in base all'attività.
    void Apply()
    {
        if (hands != null)
        {
            if (current == Activity.Reading) hands.handMode = MannequinIK.HandMode.Rest;
            else if (current == Activity.Mouse) hands.handMode = MannequinIK.HandMode.Mouse;
            else hands.handMode = MannequinIK.HandMode.Keyboard;
        }
        if (evaluator != null)
        {
            evaluator.evaluateArms = current != Activity.Reading;
            evaluator.evaluateKeyboard = current == Activity.Typing;
            evaluator.evaluateMouse = current == Activity.Mouse;
        }
    }

    void Update()
    {
        if (!running) return;

        ReadConfig(latest);
        if (!Same(latest, config))
        {
            lastChange = Time.time;

            // Attività confermate che, con la nuova regolazione, vanno confermate di nuovo.
            lostList.Clear();
            for (int i = 0; i < names.Length; i++)
            {
                bool before = IsVerified(i);
                bool after = confirmed[i] && SameFor(i, confirmedConfig[i], latest);
                if (before && !after) lostList.Add(i);
            }
            System.Array.Copy(latest, config, Settings);

            if (checking)
            {
                checking = false;
                SetMessage("Invio annullato: hai cambiato la postazione durante il controllo.", MessageKind.Info);
            }
            else if (lostList.Count > 0)
            {
                // Per esempio: "Hai regolato la tastiera: conferma di nuovo la digitazione e l'uso del mouse."
                SetMessage($"Hai regolato {ChangedSince(lostList[0])}: conferma di nuovo {JoinActivities(lostList)}.", MessageKind.Info);
            }
        }

        if (!checking) return;
        checkTimer += Time.deltaTime;
        // Esito solo dopo almeno checkSeconds e con gli angoli assestati dall'ultimo cambiamento.
        if (checkTimer >= checkSeconds && Time.time - lastChange >= SettleSeconds) FinishCheck();
    }

    // Esito dell'invio: a posto se, finito il controllo, non c'è nessuna voce critica.
    void FinishCheck()
    {
        checking = false;
        int c = (int)current;
        int critical = CountCritical();

        if (critical > 0)
        {
            failed[c] = true;
            System.Array.Copy(config, failedConfig[c], Settings);
            failedSubmits++;
            string where = ErgoEvaluator.ColorsOn ? " in rosso" : "";
            SetMessage(critical == 1
                ? $"{names[c]}: non ancora, c'è 1 voce critica{where}. Segui il suggerimento e invia di nuovo."
                : $"{names[c]}: non ancora, ci sono {critical} voci critiche{where}. Segui i suggerimenti e invia di nuovo.",
                MessageKind.Bad);
            return;
        }

        // Nessuna voce rossa: postura corretta; anche nessuna voce gialla: postura ottima.
        int attention = CountStatus(ErgoEvaluator.Status.Attention);
        confirmed[c] = true;
        failed[c] = false;
        excellent[c] = attention == 0;
        System.Array.Copy(config, confirmedConfig[c], Settings);
        string verdict = Verdict(attention);

        if (AllVerified)
        {
            if (ExcellentCount == names.Length)
                SetMessage($"{names[c]}: {verdict} Postura ottima in tutte e tre le attività!", MessageKind.Good);
            else
                SetMessage($"{names[c]}: {verdict} La postazione va bene per tutte e tre le attività.", MessageKind.Good);
            return;
        }

        int next = NextUnverified(c);
        if (goToNextOnSuccess)
        {
            // Se la prossima era già stata confermata, si spiega quale regolazione l'ha rimessa in gioco.
            string reason = confirmed[next] ? ChangedSince(next) : "";
            if (reason.Length > 0)
                SetMessage($"{names[c]}: {verdict} Prima avevi regolato {reason}: conferma di nuovo {withArticle[next]}.", MessageKind.Good);
            else
                SetMessage($"{names[c]}: {verdict} Ora {withArticle[next]}.", MessageKind.Good);
            SetActivity((Activity)next);
        }
        else
        {
            SetMessage($"{names[c]}: {verdict} Scegli la prossima attività.", MessageKind.Good);
        }
    }

    // Esito di un invio riuscito, in base alle voci gialle (in Attenzione) rimaste.
    // Con i colori esclusi i testi non parlano di colori.
    static string Verdict(int attention)
    {
        bool colors = ErgoEvaluator.ColorsOn;
        if (attention == 0) return colors ? "postura ottima, tutte le voci sono verdi!" : "postura ottima, tutte le voci sono a posto!";
        string count = attention == 1
            ? (colors ? "1 voce gialla" : "1 voce in Attenzione")
            : (colors ? $"{attention} voci gialle" : $"{attention} voci in Attenzione");
        return $"postura corretta, con {count} da tenere d'occhio.";
    }

    int CountCritical()
    {
        return CountStatus(ErgoEvaluator.Status.Critical);
    }

    // Quante voci della valutazione hanno questo stato (la riga di intestazione non conta).
    int CountStatus(ErgoEvaluator.Status status)
    {
        if (evaluator == null) return 0;
        int n = 0;
        foreach (ErgoEvaluator.ReportLine l in evaluator.Lines)
            if (l.label != null && l.status == status) n++;
        return n;
    }

    // Prossima attività ancora da confermare, nell'ordine lettura, digitazione, mouse.
    int NextUnverified(int from)
    {
        for (int k = 1; k <= names.Length; k++)
        {
            int i = (from + k) % names.Length;
            if (!IsVerified(i)) return i;
        }
        return from;
    }

    // Regolazioni che contano per l'attività e sono cambiate da quando era stata confermata:
    // "la tastiera", "la sedia e il monitor".
    string ChangedSince(int activity)
    {
        words.Clear();
        bool[] mask = relevant[activity];
        for (int k = 0; k < Settings; k++)
        {
            if (!mask[k] || confirmedConfig[activity][k] == config[k]) continue;
            if (!words.Contains(settingObjects[k])) words.Add(settingObjects[k]);
        }
        return Join(words);
    }

    // "la lettura", "la lettura e la digitazione", "la lettura, la digitazione e l'uso del mouse".
    string JoinActivities(List<int> list)
    {
        words.Clear();
        foreach (int i in list) words.Add(withArticle[i]);
        return Join(words);
    }

    static string Join(List<string> items)
    {
        string text = "";
        for (int k = 0; k < items.Count; k++)
        {
            if (k > 0) text += k == items.Count - 1 ? " e " : ", ";
            text += items[k];
        }
        return text;
    }

    void SetMessage(string text, MessageKind kind)
    {
        message = text;
        messageKind = kind;
    }

    // Regolazioni attuali arrotondate al centimetro.
    void ReadConfig(int[] c)
    {
        c[0] = workstation != null ? Cm(workstation.ChairHeightOffset) : 0;
        c[1] = desk != null ? Cm(desk.DeskHeightOffset) : 0;
        c[2] = workstation != null ? Cm(workstation.KeyboardZ) : 0;
        c[3] = monitor != null ? Cm(monitor.HeightOffset) : 0;
        c[4] = monitor != null ? Cm(monitor.DepthOffset) : 0;
        c[5] = footrest != null && footrest.IsOn ? 1 : 0;
        c[6] = mouseAdjuster != null ? Cm(mouseAdjuster.Gap) : 0;
    }

    static int Cm(float meters)
    {
        return Mathf.RoundToInt(meters * 100f);
    }

    static bool Same(int[] a, int[] b)
    {
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // Uguali nelle regolazioni che contano per l'attività.
    static bool SameFor(int activity, int[] a, int[] b)
    {
        bool[] mask = relevant[activity];
        for (int i = 0; i < a.Length; i++) if (mask[i] && a[i] != b[i]) return false;
        return true;
    }
}