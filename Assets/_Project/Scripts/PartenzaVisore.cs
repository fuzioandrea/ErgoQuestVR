using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

// Solo nel visore: all'avvio mette chi gioca nel punto di partenza e lo gira verso la postazione,
// qualunque sia la direzione in cui è girato nella stanza vera.
//  - Punto di partenza: la posizione di XR Origin nella scena (accanto alla postazione, con la porta alle spalle).
//  - Direzione: a metà tra il manichino e il pannello, così si vedono bene tutti e due.
// Aspetta che arrivi la posizione della testa e, se il visore lo sa dire, che il visore sia indossato.
// Se nel visore si ricentra la vista (tenendo premuto il tasto Meta del controller destro),
// rimette chi gioca al punto di partenza, girato di nuovo verso la postazione.
// Lo aggiunge da solo ModeManager su XR Origin in modalità visore.
public class PartenzaVisore : MonoBehaviour
{
    [Tooltip("Cosa guardare all'avvio. Se vuoto: un punto a metà tra il manichino e il pannello.")]
    public Transform lookAt;
    [Tooltip("Se attivo, quando nel visore ricentri la vista torni al punto di partenza, girato verso la postazione.")]
    public bool placeOnRecenter = true;
    [Tooltip("Secondi massimi di attesa che il visore sia indossato prima di sistemare la partenza.")]
    public float maxWait = 60f;

    XROrigin origin;
    Vector3 startPoint;
    readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();

    IEnumerator Start()
    {
        origin = GetComponent<XROrigin>();
        if (origin == null)
        {
            Debug.LogWarning("PartenzaVisore: va messo sull'oggetto con il componente XR Origin.");
            yield break;
        }
        startPoint = transform.position;

        // Aspetta la posizione della testa (e che il visore sia in testa, se lo sa dire).
        float waited = 0f;
        while (waited < maxWait && !Ready())
        {
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        yield return null;   // un fotogramma in più, con la posa della testa aggiornata
        Place();

        SubsystemManager.GetSubsystems(subsystems);
        foreach (XRInputSubsystem s in subsystems) s.trackingOriginUpdated += OnRecentered;
    }

    bool Ready()
    {
        if (origin.Camera == null) return false;
        if (origin.Camera.transform.localPosition.sqrMagnitude < 0.0001f) return false;   // nessuna posa ancora
        InputDevice head = InputDevices.GetDeviceAtXRNode(XRNode.Head);
        bool present;
        if (head.isValid && head.TryGetFeatureValue(CommonUsages.userPresence, out present)) return present;
        return true;   // il visore non dice se è indossato: basta la posa della testa
    }

    void OnRecentered(XRInputSubsystem subsystem)
    {
        if (placeOnRecenter && isActiveAndEnabled) StartCoroutine(PlaceSoon());
    }

    IEnumerator PlaceSoon()
    {
        // Qualche fotogramma perché arrivi la nuova posa della testa dopo il ricentraggio.
        yield return null;
        yield return null;
        Place();
    }

    // Gira e sposta XR Origin in modo che la testa sia sul punto di partenza e guardi verso la postazione.
    // L'altezza degli occhi resta quella vera di chi gioca.
    public void Place()
    {
        if (origin == null || origin.Camera == null) return;
        Transform cam = origin.Camera.transform;

        Vector3 want = LookDirection();
        Vector3 have = Flat(cam.forward);
        if (want == Vector3.zero || have == Vector3.zero) return;

        origin.RotateAroundCameraUsingOriginUp(Vector3.SignedAngle(have, want, Vector3.up));
        Vector3 target = startPoint;
        target.y = cam.position.y;
        origin.MoveCameraToWorldLocation(target);
    }

    // Direzione da guardare: il punto scelto, oppure a metà tra il manichino e il pannello.
    Vector3 LookDirection()
    {
        if (lookAt != null) return Flat(lookAt.position - startPoint);

        Vector3 dir = Vector3.zero;
        ProfileApplier mannequin = FindAnyObjectByType<ProfileApplier>();
        if (mannequin != null)
        {
            Animator body = mannequin.GetComponent<Animator>();
            Transform hips = body != null ? body.GetBoneTransform(HumanBodyBones.Hips) : null;
            dir += Flat((hips != null ? hips.position : mannequin.transform.position) - startPoint);
        }
        WorldUI ui = FindAnyObjectByType<WorldUI>();
        if (ui != null) dir += Flat(ui.vrPosition - startPoint);
        if (dir == Vector3.zero) dir = Flat(transform.forward);
        return Flat(dir);
    }

    static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.zero;
    }

    void OnDestroy()
    {
        foreach (XRInputSubsystem s in subsystems)
            if (s != null) s.trackingOriginUpdated -= OnRecentered;
    }
}
