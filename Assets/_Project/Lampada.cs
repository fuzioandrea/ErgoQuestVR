using UnityEngine;

// Lampada del soffitto: quando parte il gioco è spenta (a meno di spuntare Accesa All Avvio).
// Si accende e si spegne solo dalla schermata iniziale, con il piccolo pulsante in fondo al pannello.
// Serve solo all'ambiente: non cambia la valutazione della postura.
// Con Ergo Vision attiva la luce si abbassa insieme al resto della stanza (lo fa Ergo Vision).
// Va messo sulla luce della lampada (Luce Lampada).
[RequireComponent(typeof(Light))]
public class Lampada : MonoBehaviour
{
    [Tooltip("Se attivo, quando parte il gioco la lampada è già accesa.")]
    public bool accesaAllAvvio = false;

    Light luce;

    public bool IsOn { get { return luce != null && luce.enabled; } }

    void Awake()
    {
        luce = GetComponent<Light>();
        luce.enabled = accesaAllAvvio;
    }

    public void Toggle()
    {
        SetOn(!IsOn);
    }

    public void SetOn(bool on)
    {
        if (luce != null) luce.enabled = on;
    }
}