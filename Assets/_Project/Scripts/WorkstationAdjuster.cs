using UnityEngine;
using UnityEngine.InputSystem;

// Regola altezza della sedia e distanza della tastiera.
// Con i tasti del PC (solo per prove): Q / A alzano e abbassano la sedia, W / S avvicinano e allontanano la tastiera.
// Con il pannello di regolazione: usa i metodi SetChairHeightOffset e SetKeyboardZ.
public class WorkstationAdjuster : MonoBehaviour
{
    [Header("Oggetti da regolare")]
    public Transform chairRoot;    // gruppo Chair (sedia + manichino)
    public Transform chairColumn;  // colonna della sedia
    public Transform keyboard;     // tastiera (le mani del manichino la seguono)

    [Header("Comandi")]
    public bool useKeys = true;
    [Tooltip("Metri al secondo")]
    public float speed = 0.10f;

    [Header("Limiti")]
    public float chairMin = -0.10f;    // spostamento minimo della sedia in altezza
    public float chairMax = 0.25f;     // spostamento massimo della sedia in altezza
    public float keyboardMinZ = 1.70f; // più vicina al manichino
    public float keyboardMaxZ = 2.00f; // più lontana dal manichino

    float columnBaseY;
    float columnBaseScaleY;
    bool initialized;

    public float ChairHeightOffset { get { return chairRoot != null ? chairRoot.localPosition.y : 0f; } }
    public float KeyboardZ { get { return keyboard != null ? keyboard.localPosition.z : 0f; } }

    void Start()
    {
        EnsureInit();
    }

    void EnsureInit()
    {
        if (initialized) return;
        if (chairColumn != null)
        {
            columnBaseY = chairColumn.localPosition.y;
            columnBaseScaleY = chairColumn.localScale.y;
        }
        initialized = true;
    }

    void Update()
    {
        if (!useKeys) return;
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        float dt = Time.deltaTime;

        // Q / A: altezza della sedia
        float chairDir = (kb.qKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
        if (chairDir != 0f) SetChairHeightOffset(ChairHeightOffset + chairDir * speed * dt);

        // W / S: distanza della tastiera (W la avvicina al manichino)
        float keyboardDir = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
        if (keyboardDir != 0f) SetKeyboardZ(KeyboardZ - keyboardDir * speed * dt);
    }

    public void SetChairHeightOffset(float offset)
    {
        if (chairRoot == null) return;
        EnsureInit();

        Vector3 p = chairRoot.localPosition;
        p.y = Mathf.Clamp(offset, chairMin, chairMax);
        chairRoot.localPosition = p;
        UpdateColumn(p.y);
    }

    public void SetKeyboardZ(float z)
    {
        if (keyboard == null) return;

        Vector3 p = keyboard.localPosition;
        p.z = Mathf.Clamp(z, keyboardMinZ, keyboardMaxZ);
        keyboard.localPosition = p;
    }

    // Allunga o accorcia la colonna perché resti appoggiata al pavimento.
    void UpdateColumn(float chairHeightOffset)
    {
        if (chairColumn == null) return;

        Vector3 pos = chairColumn.localPosition;
        pos.y = columnBaseY - chairHeightOffset / 2f;
        chairColumn.localPosition = pos;

        Vector3 scale = chairColumn.localScale;
        scale.y = columnBaseScaleY + chairHeightOffset / 2f;
        chairColumn.localScale = scale;
    }
}