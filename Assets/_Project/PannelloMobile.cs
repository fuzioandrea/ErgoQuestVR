using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

// Solo nel visore: barra sotto il pannello del gioco, per spostarlo. Si usa con il grilletto, come i pulsanti.
//  - Un clic sulla barra: il pannello si avvicina a chi gioca (nella stessa direzione), anche stando fermi.
//  - Grilletto tenuto premuto: il pannello segue il raggio e resta girato verso chi guarda; avvicinando
//    il controller al corpo il pannello si avvicina, allontanandolo si allontana.
// Quando lasci il grilletto il pannello resta lì, e quel punto diventa la sua posizione normale
// (ci torna anche dopo il confronto prima/dopo).
// La crea WorldUI quando costruisce il pannello nel visore (su PC non c'è).
public class PannelloMobile : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Tooltip("Distanza dagli occhi, in metri, a cui arriva il pannello con un clic sulla barra.")]
    public float nearDistance = 1.25f;
    [Tooltip("Di quanto il centro del pannello avvicinato sta sotto gli occhi, in metri.")]
    public float nearDrop = 0.2f;
    [Tooltip("Quanto conta avvicinare o allontanare il controller dalla testa mentre tieni premuto: 2 = con il controller a metà distanza il pannello va a un quarto.")]
    public float depthPower = 2f;
    [Tooltip("Distanza minima e massima del pannello dal controller lungo il raggio, in metri.")]
    public Vector2 distanceRange = new Vector2(0.35f, 3f);
    [Tooltip("Altezza minima e massima del centro del pannello, in metri da terra.")]
    public Vector2 heightRange = new Vector2(0.8f, 2.1f);
    [Tooltip("Distanza minima del pannello dagli occhi, in orizzontale, in metri.")]
    public float minDistance = 0.45f;

    static readonly Color idleColor = new Color(1f, 1f, 1f, 0.45f);
    static readonly Color hoverColor = new Color(1f, 1f, 1f, 0.9f);
    static readonly Color heldColor = new Color(0.45f, 0.65f, 1f, 1f);

    WorldUI ui;
    Transform panel;        // radice del pannello
    Transform viewer;       // camera del visore
    Image bar;
    Transform holder;       // controller che tiene la barra (null = nessuno)
    Vector3 localOrigin;    // inizio del raggio, visto dal controller
    Vector3 localDir;       // direzione del raggio, vista dal controller
    float holdDistance;
    Vector3 holdOffset;
    float handStart;
    float pressTime;
    Vector3 pressHand;
    Quaternion pressRotation;
    int hovers;

    const float ClickSeconds = 0.35f;   // pressione più breve di così, senza muovere il controller = clic

    // Crea la barra sotto il pannello. La chiama WorldUI nel visore.
    public static PannelloMobile Create(WorldUI owner, RectTransform canvasRect, Transform cam, Sprite rounded)
    {
        // Zona da premere: trasparente e più grande della barra, così si prende facilmente con il raggio.
        GameObject area = new GameObject("Barra per spostare il pannello", typeof(RectTransform), typeof(Image));
        area.layer = canvasRect.gameObject.layer;
        area.transform.SetParent(canvasRect, false);
        RectTransform ar = area.GetComponent<RectTransform>();
        ar.anchorMin = new Vector2(0.5f, 0f);
        ar.anchorMax = new Vector2(0.5f, 0f);
        ar.pivot = new Vector2(0.5f, 1f);
        ar.sizeDelta = new Vector2(340f, 64f);
        ar.anchoredPosition = new Vector2(0f, -8f);
        Image hit = area.GetComponent<Image>();
        hit.color = new Color(1f, 1f, 1f, 0f);
        hit.raycastTarget = true;
        hit.canvasRenderer.cullTransparentMesh = false;   // anche se trasparente, il raggio la deve trovare

        // Barra visibile al centro della zona.
        GameObject line = new GameObject("Barra", typeof(RectTransform), typeof(Image));
        line.layer = area.layer;
        line.transform.SetParent(area.transform, false);
        RectTransform lr = line.GetComponent<RectTransform>();
        lr.anchorMin = new Vector2(0.5f, 0.5f);
        lr.anchorMax = new Vector2(0.5f, 0.5f);
        lr.sizeDelta = new Vector2(240f, 16f);
        Image visible = line.GetComponent<Image>();
        if (rounded != null)
        {
            visible.sprite = rounded;
            visible.type = Image.Type.Sliced;
            visible.pixelsPerUnitMultiplier = 3f;   // estremità arrotondate
        }
        visible.color = idleColor;
        visible.raycastTarget = false;

        PannelloMobile mover = area.AddComponent<PannelloMobile>();
        mover.ui = owner;
        mover.panel = canvasRect;
        mover.viewer = cam;
        mover.bar = visible;
        return mover;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        hovers++;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        hovers = Mathf.Max(0, hovers - 1);
    }

    // Grilletto premuto sulla barra: il pannello si attacca al raggio di quel controller.
    public void OnPointerDown(PointerEventData eventData)
    {
        TrackedDeviceEventData data = eventData as TrackedDeviceEventData;
        if (data == null || holder != null || panel == null) return;
        MonoBehaviour source = data.interactor as MonoBehaviour;
        if (source == null || data.rayPoints == null || data.rayPoints.Count < 2) return;

        Vector3 origin = data.rayPoints[0];
        Vector3 dir = data.rayPoints[1] - origin;
        if (dir.sqrMagnitude < 0.000001f) return;
        dir.Normalize();

        // Il raggio visto dal controller: così lo si ricostruisce a ogni fotogramma mentre si muove.
        holder = source.transform;
        localOrigin = holder.InverseTransformPoint(origin);
        localDir = Quaternion.Inverse(holder.rotation) * dir;

        // Distanza del pannello lungo il raggio e quanto il suo centro sta fuori dal raggio:
        // restano uguali mentre si tiene premuto, così il pannello segue senza saltare.
        holdDistance = Mathf.Clamp(Vector3.Dot(panel.position - origin, dir), distanceRange.x, distanceRange.y);
        holdOffset = panel.position - (origin + dir * holdDistance);
        handStart = HandDistance(origin);

        pressTime = Time.unscaledTime;
        pressHand = origin;
        pressRotation = holder.rotation;
    }

    // Grilletto lasciato. Se era solo un clic, il pannello si avvicina; se l'hai trascinato,
    // resta dov'è. In tutti e due i casi quel punto diventa la sua posizione normale.
    public void OnPointerUp(PointerEventData eventData)
    {
        if (holder == null) return;
        bool click = Time.unscaledTime - pressTime < ClickSeconds
            && Vector3.Distance(holder.TransformPoint(localOrigin), pressHand) < 0.04f
            && Quaternion.Angle(holder.rotation, pressRotation) < 8f;
        holder = null;
        if (click) BringCloser();
        else if (ui != null) ui.SetVrPanelHome(panel.position);
    }

    // Il pannello viene a nearDistance metri dagli occhi, nella direzione in cui si trova adesso.
    void BringCloser()
    {
        if (viewer == null || panel == null) return;
        Vector3 dir = panel.position - viewer.position;
        dir.y = 0f;
        dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Flat(viewer.forward);
        Vector3 p = viewer.position + dir * nearDistance;
        p.y = viewer.position.y - nearDrop;
        p = Limit(p);
        if (ui != null) ui.SetVrPanelHome(p);
        else panel.position = p;
    }

    void LateUpdate()
    {
        if (panel == null) return;
        if (holder != null)
        {
            Vector3 origin = holder.TransformPoint(localOrigin);
            Vector3 dir = holder.rotation * localDir;
            // Controller più vicino alla testa = pannello più vicino; più lontano = pannello più lontano.
            float ratio = Mathf.Clamp(HandDistance(origin) / handStart, 0.25f, 4f);
            float d = Mathf.Clamp(holdDistance * Mathf.Pow(ratio, depthPower), distanceRange.x, distanceRange.y);
            panel.position = Limit(origin + dir * d + holdOffset);
        }
        if (bar != null) bar.color = holder != null ? heldColor : (hovers > 0 ? hoverColor : idleColor);
    }

    // Distanza tra la testa e il controller (almeno 20 cm, così i rapporti restano tranquilli).
    float HandDistance(Vector3 hand)
    {
        if (viewer == null) return 0.4f;
        return Mathf.Max(0.2f, Vector3.Distance(hand, viewer.position));
    }

    // Il pannello non va sotto il pavimento, non sale troppo e non entra nella testa di chi gioca.
    Vector3 Limit(Vector3 p)
    {
        p.y = Mathf.Clamp(p.y, heightRange.x, heightRange.y);
        if (viewer != null)
        {
            Vector3 flat = p - viewer.position;
            flat.y = 0f;
            if (flat.magnitude < minDistance)
            {
                Vector3 dir = flat.sqrMagnitude > 0.0001f ? flat.normalized : Flat(viewer.forward);
                p.x = viewer.position.x + dir.x * minDistance;
                p.z = viewer.position.z + dir.z * minDistance;
            }
        }
        return p;
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }
}