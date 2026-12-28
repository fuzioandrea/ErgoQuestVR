using UnityEngine;

// Schermo del monitor che cambia immagine con l'attività: un documento nella lettura,
// un testo che si scrive nella digitazione, una cartella di file (o un foglio di calcolo)
// nell'uso del mouse.
// Va messo sull'oggetto "Immagine schermo" (il Quad davanti a Monitor_Screen).
// Cambia solo l'aspetto: il gioco misura la forma di Monitor_Screen, non questo Quad.
// La copia della postazione nel confronto prima/dopo ha lo stesso script e segue la stessa attività.
// Se un'immagine manca resta quella della lettura; se mancano tutte resta quella del materiale.
[RequireComponent(typeof(Renderer))]
public class SchermoAttivita : MonoBehaviour
{
    [Header("Immagini (orizzontali, circa 1,7 volte più larghe che alte)")]
    public Texture lettura;
    public Texture digitazione;
    public Texture mouse;

    [Tooltip("Lasciato vuoto viene cercato nella scena.")]
    public ActivityManager activities;

    Renderer rend;
    MaterialPropertyBlock block;
    int shown = -1;

    static readonly int BaseMapId = Shader.PropertyToID("_BaseMap");
    static readonly int MainTexId = Shader.PropertyToID("_MainTex");

    void Awake()
    {
        rend = GetComponent<Renderer>();
        block = new MaterialPropertyBlock();
        if (activities == null) activities = FindAnyObjectByType<ActivityManager>();
    }

    void OnEnable()
    {
        shown = -1;
    }

    void LateUpdate()
    {
        int i = activities != null ? activities.CurrentIndex : 0;
        if (i == shown) return;
        shown = i;

        // 0 = lettura, 1 = digitazione, 2 = mouse (stesso ordine di ActivityManager.Activity).
        Texture t = i == 1 ? digitazione : i == 2 ? mouse : lettura;
        if (t == null) t = lettura;

        rend.GetPropertyBlock(block);
        if (t != null)
        {
            block.SetTexture(BaseMapId, t);
            block.SetTexture(MainTexId, t);
        }
        else
        {
            block.Clear();
        }
        rend.SetPropertyBlock(block);
    }
}
