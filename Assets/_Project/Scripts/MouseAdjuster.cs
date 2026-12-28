using UnityEngine;

// Regola la distanza del mouse dalla tastiera.
// Il mouse sta alla destra della tastiera (per chi è seduto), alla sua stessa profondità:
// se la tastiera si avvicina o si allontana, il mouse la segue. Segue anche l'altezza
// della scrivania perché è figlio di DeskGroup.
// Con il pannello: usa il metodo SetGap. Va messo su Workstation.
public class MouseAdjuster : MonoBehaviour
{
    [Header("Oggetti")]
    public Transform mouse;      // Mouse (dentro DeskGroup)
    public Transform keyboard;   // Keyboard
    [Tooltip("Piano della scrivania (Desk_Top): il mouse non va oltre il suo bordo destro. Se vuoto, viene cercato per nome.")]
    public Transform deskTop;

    [Header("Distanza dal bordo destro della tastiera (metri)")]
    public float gapMin = 0f;
    public float gapMax = 0.40f;

    [SerializeField] float gap = 0.05f;

    public float Gap { get { return gap; } }
    public float GapCm { get { return gap * 100f; } }

    void Awake()
    {
        if (deskTop == null)
        {
            GameObject found = GameObject.Find("Desk_Top");
            if (found != null) deskTop = found.transform;
        }
        LimitToDesk();
        gap = Mathf.Clamp(gap, gapMin, gapMax);
    }

    void Update()
    {
        Place();
    }

    public void SetGap(float value)
    {
        gap = Mathf.Clamp(value, gapMin, gapMax);
        Place();
    }

    // Riduce la distanza massima se il piano non ha abbastanza spazio a destra della tastiera.
    void LimitToDesk()
    {
        if (deskTop == null || mouse == null || keyboard == null) return;
        float room = RightEdge(deskTop) - RightEdge(keyboard) - 2f * HalfWidth(mouse) - 0.02f;   // 2 cm dal bordo del piano
        if (room > gapMin && room < gapMax) gapMax = room;
    }

    void Place()
    {
        if (mouse == null || keyboard == null) return;
        Vector3 p = mouse.position;
        p.x = RightEdge(keyboard) + gap + HalfWidth(mouse);
        p.z = keyboard.position.z;
        mouse.position = p;
    }

    // Bordo destro (asse X) di un oggetto: dalla sua forma se ha un Renderer, altrimenti dalla scala.
    static float RightEdge(Transform t)
    {
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.max.x : t.position.x + t.lossyScale.x / 2f;
    }

    static float HalfWidth(Transform t)
    {
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.extents.x : t.lossyScale.x / 2f;
    }
}
