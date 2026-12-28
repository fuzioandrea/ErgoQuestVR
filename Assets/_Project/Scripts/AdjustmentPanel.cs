using UnityEngine;

// Pannello di regolazione per il PC: cursori da usare con il mouse nella finestra Game
// (sedia, scrivania, tastiera, monitor), più la casella del poggiapiedi.
// Non compare dentro al visore: per la VR servirà un pannello dedicato.
public class AdjustmentPanel : MonoBehaviour
{
    [Header("Riferimenti")]
    public WorkstationAdjuster workstation;
    public DeskAdjuster desk;
    public FootrestController footrest;
    public MonitorAdjuster monitor;

    [Header("Misure di partenza (metri)")]
    public float seatTopBase = 0.475f;      // altezza della seduta con la sedia in posizione iniziale
    public float deskTopBase = 0.74f;       // altezza del piano con la scrivania in posizione iniziale
    public float deskEdgeZ = 1.65f;         // bordo anteriore del piano
    public float keyboardHalfDepth = 0.075f;

    [Header("Visualizzazione")]
    public bool visible = true;
    [Tooltip("Se spento, il cursore della scrivania non compare (scrivania fissa).")]
    public bool showDesk = true;

    void OnGUI()
    {
        if (!visible || workstation == null || desk == null) return;

        int rows = 3 + (monitor != null ? 2 : 0) + (footrest != null ? 1 : 0);
        float w = 460f;
        float h = 45f + rows * 35f;
        float x = 10f;
        float y = Screen.height - h - 10f;
        GUI.Box(new Rect(x, y, w, h), "Regolazioni (trascina i cursori)");

        float row = y + 28f;

        // Altezza della sedia
        float chair = workstation.ChairHeightOffset;
        float seatCm = (seatTopBase + chair) * 100f;
        GUI.Label(new Rect(x + 10, row, 240, 24), $"Sedia: {seatCm:F0} cm");
        float newChair = GUI.HorizontalSlider(new Rect(x + 255, row + 6, 190, 20), chair, workstation.chairMin, workstation.chairMax);
        if (!Mathf.Approximately(newChair, chair)) workstation.SetChairHeightOffset(newChair);
        row += 35f;

        // Altezza della scrivania (cursore solo se regolabile)
        float deskOffset = desk.DeskHeightOffset;
        float deskCm = (deskTopBase + deskOffset) * 100f;
        if (showDesk)
        {
            GUI.Label(new Rect(x + 10, row, 240, 24), $"Scrivania: {deskCm:F0} cm");
            float newDesk = GUI.HorizontalSlider(new Rect(x + 255, row + 6, 190, 20), deskOffset, desk.deskMin, desk.deskMax);
            if (!Mathf.Approximately(newDesk, deskOffset)) desk.SetDeskHeightOffset(newDesk);
        }
        else
        {
            GUI.Label(new Rect(x + 10, row, 430, 24), $"Scrivania: {deskCm:F0} cm (fissa)");
        }
        row += 35f;

        // Distanza della tastiera dal bordo del piano (negativa = la tastiera sporge)
        float kz = workstation.KeyboardZ;
        float edgeCm = (kz - keyboardHalfDepth - deskEdgeZ) * 100f;
        GUI.Label(new Rect(x + 10, row, 240, 24), $"Tastiera dal bordo: {edgeCm:F0} cm");
        float newKz = GUI.HorizontalSlider(new Rect(x + 255, row + 6, 190, 20), kz, workstation.keyboardMinZ, workstation.keyboardMaxZ);
        if (!Mathf.Approximately(newKz, kz)) workstation.SetKeyboardZ(newKz);
        row += 35f;

        // Monitor: altezza del bordo superiore e distanza dal bordo del piano
        if (monitor != null)
        {
            float mh = monitor.HeightOffset;
            GUI.Label(new Rect(x + 10, row, 240, 24), $"Monitor, bordo sup.: {monitor.TopEdgeCm:F0} cm");
            float newMh = GUI.HorizontalSlider(new Rect(x + 255, row + 6, 190, 20), mh, monitor.heightMin, monitor.heightMax);
            if (!Mathf.Approximately(newMh, mh)) monitor.SetHeightOffset(newMh);
            row += 35f;

            float md = monitor.DepthOffset;
            float fromEdge = (monitor.ScreenFrontZ - deskEdgeZ) * 100f;
            GUI.Label(new Rect(x + 10, row, 240, 24), $"Monitor dal bordo: {fromEdge:F0} cm");
            float newMd = GUI.HorizontalSlider(new Rect(x + 255, row + 6, 190, 20), md, monitor.depthMin, monitor.depthMax);
            if (!Mathf.Approximately(newMd, md)) monitor.SetDepthOffset(newMd);
            row += 35f;
        }

        // Poggiapiedi
        if (footrest != null)
        {
            bool on = footrest.IsOn;
            string label = on ? $" Poggiapiedi: sì ({footrest.HeightCm:F0} cm)" : " Poggiapiedi: no";
            bool newOn = GUI.Toggle(new Rect(x + 10, row, 430, 24), on, label);
            if (newOn != on) footrest.SetOn(newOn);
        }

    }
}