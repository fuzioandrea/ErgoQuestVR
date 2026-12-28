using UnityEngine;
using UnityEngine.InputSystem;

// Regola l'altezza della scrivania.
// Con i tasti del PC (solo per prove): E / D alzano e abbassano la scrivania.
// Con il pannello di regolazione: usa il metodo SetDeskHeightOffset.
// Tastiera, mouse e monitor la seguono perché sono figli di DeskGroup;
// le gambe si allungano per restare appoggiate al pavimento.
public class DeskAdjuster : MonoBehaviour
{
    [Header("Oggetti da regolare")]
    public Transform deskRoot;   // gruppo DeskGroup (piano, tastiera, mouse, monitor, gambe)
    public Transform legLeft;    // Desk_Leg_L
    public Transform legRight;   // Desk_Leg_R

    [Header("Comandi")]
    public bool useKeys = true;
    [Tooltip("Metri al secondo")]
    public float speed = 0.10f;

    [Header("Limiti")]
    public float deskMin = -0.08f;  // spostamento minimo in altezza
    public float deskMax = 0.16f;   // spostamento massimo in altezza

    float legBaseY;
    float legBaseScaleY;
    bool initialized;

    public float DeskHeightOffset { get { return deskRoot != null ? deskRoot.localPosition.y : 0f; } }

    void Start()
    {
        EnsureInit();
    }

    void EnsureInit()
    {
        if (initialized) return;
        if (legLeft != null)
        {
            legBaseY = legLeft.localPosition.y;
            legBaseScaleY = legLeft.localScale.y;
        }
        initialized = true;
    }

    void Update()
    {
        if (!useKeys) return;
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        float dir = (kb.eKey.isPressed ? 1f : 0f) - (kb.dKey.isPressed ? 1f : 0f);
        if (dir != 0f) SetDeskHeightOffset(DeskHeightOffset + dir * speed * Time.deltaTime);
    }

    public void SetDeskHeightOffset(float offset)
    {
        if (deskRoot == null) return;
        EnsureInit();

        Vector3 p = deskRoot.localPosition;
        p.y = Mathf.Clamp(offset, deskMin, deskMax);
        deskRoot.localPosition = p;

        UpdateLeg(legLeft, p.y);
        UpdateLeg(legRight, p.y);
    }

    // Allunga o accorcia la gamba perché resti appoggiata al pavimento.
    void UpdateLeg(Transform leg, float deskHeightOffset)
    {
        if (leg == null) return;

        Vector3 pos = leg.localPosition;
        pos.y = legBaseY - deskHeightOffset / 2f;
        leg.localPosition = pos;

        Vector3 scale = leg.localScale;
        scale.y = legBaseScaleY + deskHeightOffset;
        leg.localScale = scale;
    }
}