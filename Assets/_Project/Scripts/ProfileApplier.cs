using UnityEngine;

// Applica un profilo al manichino: lo scala in base alla statura, ne cambia il colore
// e lo tiene seduto con le articolazioni delle anche alla giusta altezza sopra la seduta,
// qualunque sia la sua statura.
// Va messo sul manichino (YBot).
[RequireComponent(typeof(Animator))]
public class ProfileApplier : MonoBehaviour
{
    [Header("Profilo")]
    public CharacterProfile profile;

    [Header("Modello di base")]
    [Tooltip("Statura reale del modello in centimetri. Usa il menu del componente: Misura altezza.")]
    public float baseHeightCm = 162f;

    [Header("Colore")]
    [Tooltip("Quale materiale colorare (0 = primo). Se si colora la parte sbagliata, prova 1.")]
    public int tintMaterialIndex = 0;

    public enum SeatAnchor { HipJoints, Pelvis }

    [Header("Posizione sulla sedia")]
    [Tooltip("Se attivo, il manichino si abbassa o si alza da solo finché sta seduto alla giusta altezza.")]
    public bool autoFitToSeat = true;
    public Transform chairSeat;   // ChairSeat
    [Tooltip("Punto del corpo tenuto sopra la seduta. HipJoints = articolazioni delle anche (consigliato), Pelvis = centro del bacino.")]
    public SeatAnchor anchor = SeatAnchor.HipJoints;
    [Tooltip("Metri tra il punto scelto e la superficie della seduta, con il manichino a scala 1 (circa 9 cm per le articolazioni delle anche).")]
    public float anchorAboveSeat = 0.09f;
    [Tooltip("Correzione manuale in metri, usata solo se Auto Fit To Seat è spento.")]
    public float seatOffsetY = 0f;

    Animator animator;
    Vector3 baseLocalPosition;
    bool initialized;
    int warmupFrames = 3;

    void Awake()
    {
        animator = GetComponent<Animator>();
        baseLocalPosition = transform.localPosition;
        initialized = true;
    }

    void Start()
    {
        if (profile != null) Apply(profile);
    }

    // Cambia profilo anche durante il gioco.
    public void Apply(CharacterProfile p)
    {
        if (p == null) return;

        profile = p;

        // Scala uniforme in base alla statura
        float s = p.heightCm / baseHeightCm;
        transform.localScale = new Vector3(s, s, s);

        // Colore
        Renderer[] renderers = GetComponentsInChildren<Renderer>();
        foreach (Renderer r in renderers)
        {
            Material[] mats = r.materials;
            if (tintMaterialIndex < 0 || tintMaterialIndex >= mats.Length) continue;

            Material m = mats[tintMaterialIndex];
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", p.bodyColor);
            else if (m.HasProperty("_Color")) m.SetColor("_Color", p.bodyColor);
        }
    }

    // Prima dell'animazione di ogni fotogramma legge dove erano le anche nel fotogramma precedente
    // e sposta il manichino in verticale per riportarlo alla giusta altezza sulla seduta.
    void Update()
    {
        if (!initialized) return;

        if (autoFitToSeat)
        {
            if (chairSeat == null || animator == null) return;
            if (warmupFrames > 0) { warmupFrames--; return; }

            float refY;
            if (anchor == SeatAnchor.HipJoints)
            {
                Transform l = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                Transform r = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                if (l == null || r == null) return;
                refY = (l.position.y + r.position.y) / 2f;
            }
            else
            {
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hips == null) return;
                refY = hips.position.y;
            }

            float seatTop = chairSeat.position.y + chairSeat.lossyScale.y / 2f;
            float error = (seatTop + anchorAboveSeat * transform.lossyScale.y) - refY;
            error = Mathf.Clamp(error, -0.2f, 0.2f);
            transform.position += new Vector3(0f, error, 0f);
        }
        else
        {
            transform.localPosition = baseLocalPosition + new Vector3(0f, seatOffsetY, 0f);
        }
    }

    // Menu del componente (i tre puntini): misura l'altezza del modello in T-pose.
    [ContextMenu("Misura altezza (solo fuori da Play)")]
    void MeasureHeight()
    {
        SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr == null)
        {
            Debug.LogWarning("Nessuna mesh trovata nel manichino.");
            return;
        }

        float h = smr.bounds.size.y * 100f / transform.lossyScale.y;
        Debug.Log($"Altezza del modello: circa {h:F0} cm. Scrivi questo valore in Base Height Cm.");
    }
}