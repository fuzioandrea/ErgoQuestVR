using UnityEngine;

// Suoni del pannello, generati dal codice (nessun file audio da importare):
// un clic sui pulsanti e un accordo quando la postura inviata è ottima (tutte le voci verdi).
// Li fa partire WorldUI, che aggiunge da solo questo componente a GameManager se manca.
// Per tenere un volume diverso anche dopo il Play: su GameManager Add Component > Suoni Interfaccia,
// poi regola Volume. Per spegnere i suoni: togli la spunta a Sound in World UI.
public class SuoniInterfaccia : MonoBehaviour
{
    [Range(0f, 1f)] public float volume = 0.5f;

    const int Rate = 44100;
    AudioSource source;
    AudioClip click, excellent;

    void Awake()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;   // suono non posizionato nella stanza: uguale su PC e nel visore

        // Frequenze delle note in hertz.
        // Clic: un tocco acuto e brevissimo.
        click = Chime("Clic", new float[] { 1200f }, 0f, 0.05f, 0.3f);
        // Postura ottima: accordo maggiore (mi, sol diesis, si, mi) che sale e risuona.
        excellent = Chime("PosturaOttima", new float[] { 659.3f, 830.6f, 987.8f, 1318.5f }, 0.08f, 0.45f, 0.45f);
    }

    public void Click() { Play(click); }
    public void Excellent() { Play(excellent); }

    void Play(AudioClip clip)
    {
        if (clip == null || source == null) return;
        source.PlayOneShot(clip, volume);
    }

    // Note che partono una dopo l'altra (ogni "step" secondi) e risuonano per circa "ring" secondi,
    // come un campanello. Il picco del suono vale "amplitude".
    static AudioClip Chime(string name, float[] freqs, float step, float ring, float amplitude)
    {
        float length = step * (freqs.Length - 1) + ring;
        int total = Mathf.CeilToInt(length * Rate);
        float[] data = new float[total];
        float decay = 5f / ring;   // dopo "ring" secondi la nota è quasi spenta

        for (int i = 0; i < freqs.Length; i++)
        {
            int start = Mathf.RoundToInt(i * step * Rate);
            for (int s = start; s < total; s++)
            {
                float t = (s - start) / (float)Rate;
                float env = Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-decay * t);
                if (t > 0.01f && env < 0.0005f) break;
                // Nota con un po' di ottava sopra: suona meno "elettronica" di un'onda pura.
                data[s] += env * (Mathf.Sin(2f * Mathf.PI * freqs[i] * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * freqs[i] * t));
            }
        }

        float peak = 0f;
        for (int s = 0; s < total; s++) peak = Mathf.Max(peak, Mathf.Abs(data[s]));
        if (peak > 0f)
            for (int s = 0; s < total; s++) data[s] *= amplitude / peak;

        AudioClip clip = AudioClip.Create(name, total, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
