using UnityEngine;

// Regola altezza e distanza del monitor.
// L'altezza sposta lo schermo e allunga o accorcia il supporto; la distanza sposta tutto il monitor.
// Va messo su Workstation. Il monitor resta figlio di DeskGroup, quindi segue la scrivania.
public class MonitorAdjuster : MonoBehaviour
{
    [Header("Oggetti del monitor")]
    public Transform screen;        // Monitor_Screen
    public Transform neck;          // Monitor_Neck
    public Transform monitorBase;   // Monitor_Base

    [Header("Limiti (metri rispetto alla posizione iniziale)")]
    public float heightMin = -0.15f;
    public float heightMax = 0.15f;
    [Tooltip("Negativo = più vicino a chi è seduto")]
    public float depthMin = -0.10f;
    public float depthMax = 0.20f;

    public float HeightOffset { get; private set; }
    public float DepthOffset { get; private set; }

    // Bordo superiore dello schermo dal pavimento (cm).
    public float TopEdgeCm
    {
        get { return screen != null ? (screen.position.y + screen.lossyScale.y / 2f) * 100f : 0f; }
    }

    // Posizione Z della faccia anteriore dello schermo (metri).
    public float ScreenFrontZ
    {
        get { return screen != null ? screen.position.z - screen.lossyScale.z / 2f : 0f; }
    }

    float screenBaseY, screenBaseZ;
    float neckBaseY, neckBaseZ, neckBaseScaleY;
    float baseBaseZ;
    bool initialized;

    void Awake()
    {
        EnsureInit();
    }

    void EnsureInit()
    {
        if (initialized) return;
        if (screen != null) { screenBaseY = screen.localPosition.y; screenBaseZ = screen.localPosition.z; }
        if (neck != null) { neckBaseY = neck.localPosition.y; neckBaseZ = neck.localPosition.z; neckBaseScaleY = neck.localScale.y; }
        if (monitorBase != null) baseBaseZ = monitorBase.localPosition.z;
        initialized = true;
    }

    public void SetHeightOffset(float h)
    {
        EnsureInit();
        HeightOffset = Mathf.Clamp(h, heightMin, heightMax);

        if (screen != null)
        {
            Vector3 p = screen.localPosition;
            p.y = screenBaseY + HeightOffset;
            screen.localPosition = p;
        }
        if (neck != null)
        {
            // Il supporto resta appoggiato alla base e arriva sotto lo schermo.
            Vector3 p = neck.localPosition;
            p.y = neckBaseY + HeightOffset / 2f;
            neck.localPosition = p;

            Vector3 sc = neck.localScale;
            sc.y = Mathf.Max(0.01f, neckBaseScaleY + HeightOffset);
            neck.localScale = sc;
        }
    }

    public void SetDepthOffset(float d)
    {
        EnsureInit();
        DepthOffset = Mathf.Clamp(d, depthMin, depthMax);

        if (screen != null) { Vector3 p = screen.localPosition; p.z = screenBaseZ + DepthOffset; screen.localPosition = p; }
        if (neck != null) { Vector3 p = neck.localPosition; p.z = neckBaseZ + DepthOffset; neck.localPosition = p; }
        if (monitorBase != null) { Vector3 p = monitorBase.localPosition; p.z = baseBaseZ + DepthOffset; monitorBase.localPosition = p; }
    }
}
