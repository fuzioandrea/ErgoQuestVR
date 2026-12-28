using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Telemetria della sessione: registra in un file CSV, che si apre con Excel, quello che succede nel gioco.
// - Il file si chiama CODICE_CONDIZIONE_DATA.csv (per esempio 012_A_2026-11-18.csv); se esiste già,
//   si aggiunge _2, _3... così una seconda partita non cancella la prima.
// - Sta nella cartella Telemetria: nell'editor accanto alla cartella Assets del progetto, nel programma
//   per Windows accanto al gioco, nell'app autonoma del visore nella cartella dei dati dell'app.
// - Una riga ogni secondo (campione) e una riga per ogni evento: fasi del gioco, scelta e cambio di persona,
//   attività, postazione di partenza, regolazioni, invio della postura con l'esito, Ergo Vision, colori, lampada.
// - Ogni riga ha lo stato completo: fase, persona, attività, regolazioni e, durante le missioni,
//   angoli e misura e stato (OK, Attenzione, Critico) di ogni voce valutata.
// - Separatore ; e virgola decimale, come vuole Excel in italiano; UTF-8 con BOM per le lettere accentate.
// Va messo su GameManager (se manca lo aggiunge WorldUI). La sessione si apre dalla schermata dei dati.
public class Telemetria : MonoBehaviour
{
    [Tooltip("Se attivo, all'avvio compare la schermata per codice utente e condizione e la sessione viene registrata.")]
    public bool attiva = true;
    [Tooltip("Secondi tra un campione e il successivo.")]
    public float intervallo = 1f;
    [Tooltip("Secondi senza modifiche dopo cui una regolazione viene registrata: un cursore trascinato fa una riga sola.")]
    public float attesaRegolazione = 0.6f;
    [Tooltip("Cartella dei file. Se vuota: la cartella Telemetria accanto al progetto (o accanto al gioco).")]
    public string cartella = "";

    [Header("Riferimenti (se vuoti, vengono cercati nella scena)")]
    public GameFlow flow;
    public WorldUI ui;
    public ErgoVision ergoVision;
    public Lampada lampada;
    public ModeManager modalita;

    public bool InCorso { get { return writer != null; } }
    public string Codice { get; private set; } = "";
    public string Condizione { get; private set; } = "";
    public string PercorsoFile { get; private set; } = "";
    public string Errore { get; private set; } = "";

    // Voci della valutazione, nello stesso ordine delle colonne (misura e stato per ognuna).
    static readonly string[] voci =
    {
        "Collo", "Tronco", "Spalla", "Gomito", "Anca", "Ginocchio", "Piedi", "Tastiera",
        "Altezza del mouse", "Distanza del mouse", "Allineamento del mouse", "Sguardo", "Distanza dal monitor"
    };

    // Regolazioni della postazione in centimetri.
    struct Setup
    {
        public float chair, desk, keyboard, mouse, monitorTop, monitorShift;
        public bool footrest;
    }

    StreamWriter writer;
    float startTime;
    float nextSample;
    readonly StringBuilder sb = new StringBuilder(2048);

    // Stato dell'ultimo fotogramma, per riconoscere gli eventi.
    string lastPhase = "";
    string lastPerson = "";
    GameFlow.State lastState;
    int lastActivity = -1;
    bool lastVision, lastColors, lastLamp, lastChecking;
    int submittedActivity = -1;

    // Postura durante il controllo dell'invio. La riga "Invio postura" usa questa, perché quando arriva
    // l'esito il gioco è già passato all'attività successiva e la valutazione è già quella nuova.
    bool hasSnapshot, useSnapshot;
    string snapActivity = "";
    readonly float[] snapAngles = new float[7];
    readonly List<ErgoEvaluator.ReportLine> snapLines = new List<ErgoEvaluator.ReportLine>();
    bool waitingStart;      // nuova persona: si aspetta che il gioco finisca di scegliere la partenza
    Setup committed;        // regolazioni già registrate
    Setup lastSeen;         // regolazioni dell'ultimo fotogramma
    bool pending;           // regolazione in corso, non ancora registrata
    float pendingSince;

    void Awake()
    {
        FindReferences();
    }

    void FindReferences()
    {
        if (flow == null) flow = FindAnyObjectByType<GameFlow>();
        if (ui == null) ui = FindAnyObjectByType<WorldUI>();
        if (ergoVision == null) ergoVision = FindAnyObjectByType<ErgoVision>();
        if (lampada == null) lampada = FindAnyObjectByType<Lampada>();
        if (modalita == null) modalita = FindAnyObjectByType<ModeManager>();
    }

    // ---------- File e sessione ----------

    public string Cartella()
    {
        if (!string.IsNullOrEmpty(cartella)) return cartella;
        if (Application.platform == RuntimePlatform.Android)
            return Path.Combine(Application.persistentDataPath, "Telemetria");
        DirectoryInfo parent = Directory.GetParent(Application.dataPath);
        return Path.Combine(parent != null ? parent.FullName : Application.persistentDataPath, "Telemetria");
    }

    // Nome del file per questo codice e questa condizione, con la data di oggi: se esiste già, _2, _3...
    public string NomeFile(string codice, string condizione)
    {
        string baseName = $"{codice}_{condizione}_{DateTime.Now:yyyy-MM-dd}";
        string name = baseName + ".csv";
        try
        {
            string dir = Cartella();
            for (int n = 2; File.Exists(Path.Combine(dir, name)) && n < 1000; n++) name = $"{baseName}_{n}.csv";
        }
        catch (Exception) { }
        return name;
    }

    // Apre il file e comincia a registrare. Restituisce false (con il motivo in Errore) se il file non si crea.
    public bool AvviaSessione(string codice, string condizione)
    {
        ChiudiSessione("Nuova sessione");
        FindReferences();
        Errore = "";
        try
        {
            string dir = Cartella();
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, NomeFile(codice, condizione));
            writer = new StreamWriter(path, false, new UTF8Encoding(true));
            writer.AutoFlush = true;   // ogni riga finisce subito sul disco: niente dati persi se il gioco si chiude male
            PercorsoFile = path;
        }
        catch (Exception e)
        {
            writer = null;
            Errore = e.Message;
            Debug.LogError("Telemetria: impossibile creare il file. " + e.Message);
            return false;
        }

        Codice = codice;
        Condizione = condizione;
        startTime = Time.unscaledTime;
        nextSample = startTime;
        WriteHeader();
        ResetTracking();
        string mode = IsVR() ? "visore" : "PC";
        Evento("Inizio sessione", $"codice {codice}, condizione {condizione}, {mode}");
        Debug.Log("Telemetria: registrazione in " + PercorsoFile);
        return true;
    }

    public void ChiudiSessione(string motivo)
    {
        if (writer == null) return;
        try { Evento("Fine sessione", motivo); } catch (Exception) { }
        try { writer.Close(); } catch (Exception) { }
        writer = null;
    }

    void OnApplicationQuit()
    {
        ChiudiSessione("Chiusura del gioco");
    }

    void OnDestroy()
    {
        if (writer == null) return;
        try { writer.Close(); } catch (Exception) { }
        writer = null;
    }

    // ---------- Eventi ----------

    void ResetTracking()
    {
        lastPhase = Fase();
        lastPerson = flow != null ? flow.CurrentPersonName : "";
        if (flow != null) lastState = flow.state;
        lastActivity = -1;
        lastVision = ergoVision != null && ergoVision.IsOn;
        lastColors = ErgoEvaluator.ColorsOn;
        lastLamp = lampada != null && lampada.IsOn;
        lastChecking = false;
        submittedActivity = -1;
        waitingStart = flow != null && flow.IsPlaying;
        committed = lastSeen = ReadSetup();
        pending = false;
    }

    void Update()
    {
        if (writer == null || flow == null) return;
        float now = Time.unscaledTime;
        bool playing = flow.IsPlaying;
        ActivityManager activities = flow.activities;

        // Fasi del gioco e persone.
        string phase = Fase();
        string person = flow.CurrentPersonName;
        bool newPerson = false;
        if (phase != lastPhase)
        {
            if (flow.state == GameFlow.State.First && lastState == GameFlow.State.Selection) Evento("Scelta persona", person);
            Evento("Fase", person.Length > 0 ? $"{phase} ({person})" : phase);
            newPerson = playing;
        }
        else if (flow.state == GameFlow.State.First && person != lastPerson && lastPerson.Length > 0)
        {
            Evento("Cambio persona", $"da {lastPerson} a {person}");
            newPerson = true;
        }
        lastPhase = phase;
        lastPerson = person;
        lastState = flow.state;
        if (newPerson)
        {
            waitingStart = true;
            pending = false;
            lastActivity = -1;
            lastChecking = false;
            submittedActivity = -1;
            hasSnapshot = false;
        }

        // Postazione di partenza, appena il gioco ha finito di sceglierla.
        if (waitingStart && playing && !flow.StartChecking)
        {
            Setup start = ReadSetup();
            Evento("Postazione di partenza", Describe(start));
            committed = lastSeen = start;
            pending = false;
            waitingStart = false;
        }

        // Regolazioni: una riga quando il valore resta fermo per qualche decimo di secondo.
        Setup current = ReadSetup();
        if (playing && !waitingStart)
        {
            if (!Same(current, lastSeen)) { pending = true; pendingSince = now; }
            if (pending && now - pendingSince >= attesaRegolazione) FlushAdjustment(current);
        }
        else
        {
            committed = current;
            pending = false;
        }
        lastSeen = current;

        // Invio della postura: all'inizio del controllo si ricorda l'attività, alla fine si scrive l'esito.
        bool checking = playing && activities != null && activities.Checking;
        if (checking) TakeSnapshot(activities);
        if (checking && !lastChecking)
        {
            if (pending) FlushAdjustment(current);
            submittedActivity = activities.CurrentIndex;
        }
        else if (!checking && lastChecking && submittedActivity >= 0 && activities != null)
        {
            string result;
            if (activities.IsVerified(submittedActivity))
                result = activities.IsExcellent(submittedActivity) ? "riuscito, postura ottima" : "riuscito, postura corretta";
            else
            {
                int critical = CountCritical();
                result = critical == 1 ? "non riuscito, 1 voce critica" : $"non riuscito, {critical} voci critiche";
            }
            useSnapshot = hasSnapshot;
            Evento("Invio postura", $"{activities.Name(submittedActivity)}: {result}");
            useSnapshot = false;
            hasSnapshot = false;
            submittedActivity = -1;
        }
        lastChecking = checking;

        // Attività scelta (dopo l'esito dell'invio, che può far passare alla prossima).
        int activity = playing && activities != null ? activities.CurrentIndex : -1;
        if (activity >= 0 && activity != lastActivity) Evento("Attività", activities.Name(activity));
        lastActivity = activity;

        // Pulsanti: Ergo Vision, colori della valutazione, lampada.
        bool vision = ergoVision != null && ergoVision.IsOn;
        if (vision != lastVision) Evento("Ergo Vision", vision ? "accesa" : "spenta");
        lastVision = vision;
        bool colors = ErgoEvaluator.ColorsOn;
        if (colors != lastColors) Evento("Colori della valutazione", colors ? "inclusi" : "esclusi");
        lastColors = colors;
        bool lamp = lampada != null && lampada.IsOn;
        if (lamp != lastLamp) Evento("Lampada", lamp ? "accesa" : "spenta");
        lastLamp = lamp;

        // Campione ogni secondo.
        if (now >= nextSample)
        {
            Riga("campione", "", "");
            float step = Mathf.Max(0.1f, intervallo);
            nextSample += step;
            if (nextSample <= now) nextSample = now + step;
        }
    }

    void FlushAdjustment(Setup current)
    {
        if (!Same(current, committed)) Evento("Regolazione", Diff(committed, current));
        committed = current;
        pending = false;
    }

    int CountCritical()
    {
        int n = 0;
        List<ErgoEvaluator.ReportLine> lines = hasSnapshot ? snapLines
            : (flow != null && flow.evaluator != null ? flow.evaluator.Lines : null);
        if (lines == null) return 0;
        foreach (ErgoEvaluator.ReportLine l in lines)
            if (l.label != null && l.status == ErgoEvaluator.Status.Critical) n++;
        return n;
    }

    // Copia attività, angoli e voci mentre il gioco controlla la postura inviata.
    void TakeSnapshot(ActivityManager activities)
    {
        AngleCalculator a = flow.angles;
        if (a == null || flow.evaluator == null) { hasSnapshot = false; return; }
        snapActivity = activities.Name(activities.CurrentIndex);
        snapAngles[0] = a.neck; snapAngles[1] = a.trunk; snapAngles[2] = a.shoulder; snapAngles[3] = a.elbow;
        snapAngles[4] = a.hip; snapAngles[5] = a.knee; snapAngles[6] = a.ankle;
        snapLines.Clear();
        snapLines.AddRange(flow.evaluator.Lines);
        hasSnapshot = true;
    }

    // Fase per la colonna "fase": le schermate di WorldUI prima del gioco, poi gli stati di GameFlow.
    string Fase()
    {
        if (ui != null && ui.SchermataAttuale.Length > 0) return ui.SchermataAttuale;
        if (flow == null) return "";
        switch (flow.state)
        {
            case GameFlow.State.Selection: return "Scelta della persona";
            case GameFlow.State.First: return "Persona 1";
            case GameFlow.State.Comparison: return "Confronto";
            case GameFlow.State.Transition: return "Riepilogo persona 1";
            case GameFlow.State.Second: return "Persona 2";
            case GameFlow.State.End: return "Fine";
            default: return flow.state.ToString();
        }
    }

    bool IsVR()
    {
        return modalita != null && modalita.IsVR;
    }

    // ---------- Regolazioni ----------

    Setup ReadSetup()
    {
        Setup s = new Setup();
        if (flow == null) return s;
        AdjustmentPanel p = flow.panel;
        if (p != null && flow.workstation != null)
        {
            s.chair = (p.seatTopBase + flow.workstation.ChairHeightOffset) * 100f;
            s.keyboard = (flow.workstation.KeyboardZ - p.keyboardHalfDepth - p.deskEdgeZ) * 100f;
        }
        if (p != null && flow.desk != null) s.desk = (p.deskTopBase + flow.desk.DeskHeightOffset) * 100f;
        if (flow.mouseAdjuster != null) s.mouse = flow.mouseAdjuster.GapCm;
        if (flow.monitor != null)
        {
            s.monitorTop = flow.monitor.TopEdgeCm;
            s.monitorShift = flow.monitor.DepthOffset * 100f;
        }
        s.footrest = flow.footrest != null && flow.footrest.IsOn;
        return s;
    }

    static bool Changed(float a, float b)
    {
        return Mathf.Abs(a - b) >= 0.05f;
    }

    static bool Same(Setup a, Setup b)
    {
        return !Changed(a.chair, b.chair) && !Changed(a.desk, b.desk) && !Changed(a.keyboard, b.keyboard)
            && !Changed(a.mouse, b.mouse) && !Changed(a.monitorTop, b.monitorTop) && !Changed(a.monitorShift, b.monitorShift)
            && a.footrest == b.footrest;
    }

    static string Describe(Setup s)
    {
        string footrest = s.footrest ? "con poggiapiedi" : "senza poggiapiedi";
        return $"sedia {Num(s.chair, 1)} cm, scrivania {Num(s.desk, 1)} cm, tastiera a {Num(s.keyboard, 1)} cm dal bordo, "
            + $"mouse a {Num(s.mouse, 1)} cm dalla tastiera, monitor con bordo superiore a {Num(s.monitorTop, 1)} cm, "
            + $"monitor spostato di {Num(s.monitorShift, 1)} cm, {footrest}";
    }

    static string Diff(Setup a, Setup b)
    {
        List<string> parts = new List<string>();
        if (Changed(a.chair, b.chair)) parts.Add($"sedia {Num(a.chair, 1)} → {Num(b.chair, 1)} cm");
        if (Changed(a.desk, b.desk)) parts.Add($"scrivania {Num(a.desk, 1)} → {Num(b.desk, 1)} cm");
        if (Changed(a.keyboard, b.keyboard)) parts.Add($"tastiera dal bordo {Num(a.keyboard, 1)} → {Num(b.keyboard, 1)} cm");
        if (Changed(a.mouse, b.mouse)) parts.Add($"mouse dalla tastiera {Num(a.mouse, 1)} → {Num(b.mouse, 1)} cm");
        if (Changed(a.monitorTop, b.monitorTop)) parts.Add($"bordo superiore del monitor {Num(a.monitorTop, 1)} → {Num(b.monitorTop, 1)} cm");
        if (Changed(a.monitorShift, b.monitorShift)) parts.Add($"spostamento del monitor {Num(a.monitorShift, 1)} → {Num(b.monitorShift, 1)} cm");
        if (a.footrest != b.footrest) parts.Add(b.footrest ? "poggiapiedi messo" : "poggiapiedi tolto");
        return string.Join(", ", parts);
    }

    // ---------- Scrittura del CSV ----------

    void WriteHeader()
    {
        sb.Length = 0;
        foreach (string c in new[] {
            "data", "ora", "tempo_s", "codice", "condizione", "modalita", "colori", "lampada",
            "tipo", "evento", "dettaglio", "fase", "persona", "attivita", "ergo_vision",
            "sedia_cm", "scrivania_cm", "tastiera_bordo_cm", "mouse_tastiera_cm", "monitor_bordo_sup_cm",
            "monitor_spostamento_cm", "poggiapiedi",
            "collo_gradi", "tronco_gradi", "spalla_gradi", "gomito_gradi", "anca_gradi", "ginocchio_gradi", "caviglia_gradi" })
            Add(c);
        foreach (string v in voci)
        {
            string slug = v.ToLowerInvariant().Replace(' ', '_');
            Add(slug + "_misura");
            Add(slug + "_stato");
        }
        Write();
    }

    void Evento(string evento, string dettaglio)
    {
        Riga("evento", evento, dettaglio);
    }

    // Evento scritto da un altro script, per esempio le pagine del tutorial (WorldUI). Senza sessione non fa niente.
    public void Annota(string evento, string dettaglio)
    {
        if (writer != null) Evento(evento, dettaglio);
    }

    void Riga(string tipo, string evento, string dettaglio)
    {
        if (writer == null) return;
        DateTime t = DateTime.Now;
        bool playing = flow != null && flow.IsPlaying;
        ActivityManager activities = flow != null ? flow.activities : null;

        sb.Length = 0;
        Add(t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add(t.ToString("HH:mm:ss", CultureInfo.InvariantCulture));
        Add(Num(Time.unscaledTime - startTime, 1));
        Add(Codice);
        Add(Condizione);
        Add(IsVR() ? "visore" : "PC");
        Add(ErgoEvaluator.ColorsOn ? "inclusi" : "esclusi");
        Add(lampada != null && lampada.IsOn ? "accesa" : "spenta");
        Add(tipo);
        Add(evento);
        Add(dettaglio);
        Add(Fase());
        Add(flow != null ? flow.CurrentPersonName : "");
        bool snap = useSnapshot && hasSnapshot;
        Add(snap ? snapActivity : (playing && activities != null ? activities.Name(activities.CurrentIndex) : ""));
        Add(ergoVision != null && ergoVision.IsOn ? "accesa" : "spenta");

        Setup s = ReadSetup();
        Add(Num(s.chair, 1));
        Add(Num(s.desk, 1));
        Add(Num(s.keyboard, 1));
        Add(Num(s.mouse, 1));
        Add(Num(s.monitorTop, 1));
        Add(Num(s.monitorShift, 1));
        Add(s.footrest ? "sì" : "no");

        // Angoli e voci solo durante le missioni: fuori dal gioco il manichino non sta lavorando.
        AngleCalculator a = flow != null ? flow.angles : null;
        if (snap)
        {
            for (int i = 0; i < snapAngles.Length; i++) Add(Num(snapAngles[i], 1));
        }
        else if (playing && a != null)
        {
            Add(Num(a.neck, 1)); Add(Num(a.trunk, 1)); Add(Num(a.shoulder, 1)); Add(Num(a.elbow, 1));
            Add(Num(a.hip, 1)); Add(Num(a.knee, 1)); Add(Num(a.ankle, 1));
        }
        else
        {
            for (int i = 0; i < 7; i++) Add("");
        }

        List<ErgoEvaluator.ReportLine> lines = snap ? snapLines : (playing && flow.evaluator != null ? flow.evaluator.Lines : null);
        foreach (string v in voci)
        {
            ErgoEvaluator.ReportLine line;
            if (FindLine(lines, v, out line))
            {
                Add(line.measure);
                Add(ErgoEvaluator.StateText(line.status));
            }
            else
            {
                Add("");
                Add("");
            }
        }
        Write();
    }

    static bool FindLine(List<ErgoEvaluator.ReportLine> lines, string label, out ErgoEvaluator.ReportLine found)
    {
        found = new ErgoEvaluator.ReportLine();
        if (lines == null) return false;
        foreach (ErgoEvaluator.ReportLine l in lines)
        {
            if (l.label != label) continue;
            found = l;
            return true;
        }
        return false;
    }

    // Aggiunge un campo, tra virgolette se contiene ; virgolette o a capo.
    void Add(string value)
    {
        if (value == null) value = "";
        if (value.IndexOf(';') >= 0 || value.IndexOf('"') >= 0 || value.IndexOf('\n') >= 0)
            value = "\"" + value.Replace("\"", "\"\"") + "\"";
        sb.Append(value).Append(';');
    }

    void Write()
    {
        if (writer == null) return;
        if (sb.Length > 0) sb.Length--;   // toglie l'ultimo ;
        try
        {
            writer.WriteLine(sb.ToString());
        }
        catch (Exception e)
        {
            Debug.LogError("Telemetria: errore di scrittura. " + e.Message);
        }
    }

    // Numero con la virgola decimale, come lo legge Excel in italiano.
    static string Num(float value, int decimals)
    {
        return value.ToString("F" + decimals, CultureInfo.InvariantCulture).Replace('.', ',');
    }
}