using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.UI;
using UnityEngine.XR.Management;

// Sceglie all'avvio tra modalità visore e modalità PC.
//  - Visore: se il visore è collegato (Meta Horizon Link attivo, con cavo o Air Link), usa XR Origin e il pannello nella scena.
//    All'avvio chi gioca viene messo nel punto di XR Origin, girato verso la postazione (Partenza Visore).
//  - PC: spegne XR Origin, accende la camera per il PC e mette il pannello a destra dello schermo.
// Prepara anche l'EventSystem con il modulo di input giusto: controller nel visore, mouse su PC.
// Va messo su GameManager. Gira prima degli altri script, così XR Origin viene spento prima di partire.
[DefaultExecutionOrder(-1000)]
public class ModeManager : MonoBehaviour
{
    [Header("Riferimenti")]
    [Tooltip("Il rig del visore: XR Origin (XR Rig).")]
    public GameObject xrOrigin;
    [Tooltip("La camera per la modalità PC (PC Camera).")]
    public Camera pcCamera;
    [Tooltip("Il pannello del gioco (componente World UI su GameManager).")]
    public WorldUI ui;

    [Header("Modalità")]
    [Tooltip("Se attivo, usa sempre la modalità PC, anche con il visore collegato.")]
    public bool forcePcMode = false;
    [Tooltip("Parte della larghezza dello schermo usata dalla scena in modalità PC; il resto, a destra, è per il pannello.")]
    [Range(0.5f, 1f)] public float pcViewWidth = 0.66f;

    public bool IsVR { get; private set; }

    Camera activeCamera;

    void Awake()
    {
        IsVR = !forcePcMode && HeadsetConnected();

        if (IsVR)
        {
            if (pcCamera != null) pcCamera.gameObject.SetActive(false);
            if (xrOrigin != null)
            {
                xrOrigin.SetActive(true);
                activeCamera = xrOrigin.GetComponentInChildren<Camera>(true);
                // Partenza: testa sul punto di XR Origin, girata verso il manichino e il pannello.
                if (xrOrigin.GetComponent<PartenzaVisore>() == null) xrOrigin.AddComponent<PartenzaVisore>();
            }
        }
        else
        {
            if (xrOrigin != null) xrOrigin.SetActive(false);
            if (pcCamera != null)
            {
                pcCamera.gameObject.SetActive(true);
                pcCamera.rect = new Rect(0f, 0f, pcViewWidth, 1f);
                // Se il visore è collegato ma si gioca su PC, la camera del PC non disegna nel visore.
                // Con URP si fa da qui (stereoTargetEye vale solo per il vecchio renderer e dava un avviso).
                var camData = pcCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
                if (camData != null) camData.allowXRRendering = false;
                activeCamera = pcCamera;
            }
        }

        SetupEventSystem();

        if (IsVR) Debug.Log("ErgoQuest: modalità visore");
        else if (forcePcMode) Debug.Log("ErgoQuest: modalità PC (Force Pc Mode attivo)");
        else Debug.Log("ErgoQuest: modalità PC (nessun visore trovato)");
    }

    void Start()
    {
        if (ui != null) ui.Build(IsVR, activeCamera);
        else Debug.LogWarning("ModeManager: collega il componente World UI nel campo Ui.");
    }

    // Il visore è collegato se OpenXR è partito con il runtime di Meta Horizon Link.
    // XRSettings.isDeviceActive da solo non basta: con OpenXR, e ancora di più con Air Link,
    // la sessione del visore parte qualche frame dopo l'avvio, quindi in Awake può essere
    // ancora falso anche con il visore collegato. Il loader attivo invece c'è già:
    // senza visore collegato OpenXR non parte e il loader resta vuoto.
    static bool HeadsetConnected()
    {
        if (XRSettings.isDeviceActive) return true;
        XRGeneralSettings settings = XRGeneralSettings.Instance;
        return settings != null && settings.Manager != null && settings.Manager.activeLoader != null;
    }

    // Un solo EventSystem con un solo modulo attivo:
    // XR UI Input Module per i raggi dei controller, Input System UI Input Module per il mouse.
    void SetupEventSystem()
    {
        EventSystem es = FindAnyObjectByType<EventSystem>();
        if (es == null) es = new GameObject("EventSystem").AddComponent<EventSystem>();

        foreach (BaseInputModule module in es.GetComponents<BaseInputModule>()) module.enabled = false;

        if (IsVR)
        {
            XRUIInputModule xrModule = es.GetComponent<XRUIInputModule>();
            if (xrModule == null) xrModule = es.gameObject.AddComponent<XRUIInputModule>();
            xrModule.enabled = true;
        }
        else
        {
            InputSystemUIInputModule mouseModule = es.GetComponent<InputSystemUIInputModule>();
            if (mouseModule == null) mouseModule = es.gameObject.AddComponent<InputSystemUIInputModule>();
            mouseModule.enabled = true;
        }
    }
}