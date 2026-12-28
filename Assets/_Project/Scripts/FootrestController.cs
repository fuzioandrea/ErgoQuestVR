using UnityEngine;
using UnityEngine.InputSystem;

// Poggiapiedi: si attiva e disattiva dal pannello di regolazione o con il tasto P (prove su PC).
// Quando è attivo, il manichino appoggia i piedi sopra il poggiapiedi invece che sul pavimento,
// quindi anche la sedia adatta alle sue gambe diventa più alta.
// Va messo su Workstation (che resta sempre attivo).
public class FootrestController : MonoBehaviour
{
    [Header("Riferimenti")]
    public GameObject footrest;   // il cubo Footrest
    public MannequinIK feet;      // il manichino (YBot)

    [Header("Comandi")]
    public bool useKeys = true;

    public bool IsOn { get { return footrest != null && footrest.activeSelf; } }

    // Altezza della superficie del poggiapiedi in centimetri.
    public float HeightCm
    {
        get
        {
            if (footrest == null) return 0f;
            Transform t = footrest.transform;
            return (t.position.y + t.lossyScale.y / 2f) * 100f;
        }
    }

    void Start()
    {
        Apply();
    }

    void Update()
    {
        if (!useKeys) return;
        Keyboard kb = Keyboard.current;
        if (kb != null && kb.pKey.wasPressedThisFrame) SetOn(!IsOn);
    }

    public void SetOn(bool on)
    {
        if (footrest == null) return;
        footrest.SetActive(on);
        Apply();
    }

    // Aggiorna la superficie su cui il manichino appoggia i piedi.
    void Apply()
    {
        if (feet == null) return;
        feet.floorY = IsOn ? HeightCm / 100f : 0f;
    }
}
