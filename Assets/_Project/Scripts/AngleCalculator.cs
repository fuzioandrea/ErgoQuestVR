using UnityEngine;

// Calcola gli angoli articolari del manichino (lato scelto) dallo scheletro umanoide.
// Convenzioni dai file del team SAFETi. Valori provvisori da validare con gli esperti.
// I valori sono "addolciti" nel tempo (media mobile) perché l'animazione di digitazione
// muove continuamente braccia e testa e i numeri grezzi oscillano.
[RequireComponent(typeof(Animator))]
public class AngleCalculator : MonoBehaviour
{
    public enum Side { Left, Right }
    public Side side = Side.Right;
    public bool showOnScreen = true;

    [Header("Media nel tempo")]
    [Tooltip("Secondi per stabilizzare i valori. 0 = valori grezzi, senza media.")]
    public float smoothTime = 0.5f;

    [Header("Angoli (gradi)")]
    public float neck;      // asse del collo rispetto alla verticale (0 = verticale)
    public float trunk;     // asse del tronco rispetto all'orizzontale in avanti (90 = verticale)
    public float shoulder;  // braccio rispetto al tronco (0 = braccio lungo il tronco)
    public float elbow;     // angolo interno spalla-gomito-polso (in 3D)
    public float hip;       // angolo interno tronco-anca-ginocchio
    public float knee;      // angolo interno anca-ginocchio-caviglia
    public float ankle;     // angolo interno ginocchio-caviglia-punta del piede

    Animator animator;
    bool initialized;

    void Awake()
    {
        animator = GetComponent<Animator>();
    }

    Transform B(HumanBodyBones bone)
    {
        return animator.GetBoneTransform(bone);
    }

    // Proietta un vettore sul piano sagittale (il piano che contiene "avanti" e "su").
    Vector3 Sag(Vector3 v)
    {
        return Vector3.ProjectOnPlane(v, transform.right);
    }

    // Angolo interno in P2 tra i segmenti P2->P1 e P2->P3.
    float Interior(Transform p1, Transform p2, Transform p3)
    {
        return Vector3.Angle(Sag(p1.position - p2.position), Sag(p3.position - p2.position));
    }

    // Media mobile esponenziale: avvicina "value" al valore grezzo "raw".
    void Smooth(ref float value, float raw)
    {
        if (!initialized || smoothTime <= 0f)
        {
            value = raw;
            return;
        }
        float k = 1f - Mathf.Exp(-Time.deltaTime / smoothTime);
        value += (raw - value) * k;
    }

    // LateUpdate: legge la posa dopo che l'Animator l'ha applicata.
    void LateUpdate()
    {
        bool r = side == Side.Right;

        Transform head = B(HumanBodyBones.Head);
        Transform neckBone = B(HumanBodyBones.Neck);
        Transform hips = B(HumanBodyBones.Hips);
        Transform spine = B(HumanBodyBones.Spine);
        Transform upperArm = B(r ? HumanBodyBones.RightUpperArm : HumanBodyBones.LeftUpperArm);
        Transform lowerArm = B(r ? HumanBodyBones.RightLowerArm : HumanBodyBones.LeftLowerArm);
        Transform hand = B(r ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
        Transform upperLeg = B(r ? HumanBodyBones.RightUpperLeg : HumanBodyBones.LeftUpperLeg);
        Transform lowerLeg = B(r ? HumanBodyBones.RightLowerLeg : HumanBodyBones.LeftLowerLeg);
        Transform foot = B(r ? HumanBodyBones.RightFoot : HumanBodyBones.LeftFoot);
        Transform toes = B(r ? HumanBodyBones.RightToes : HumanBodyBones.LeftToes);

        if (head == null || neckBone == null || hips == null || spine == null ||
            upperArm == null || lowerArm == null || hand == null ||
            upperLeg == null || lowerLeg == null || foot == null || toes == null)
        {
            return; // scheletro incompleto: controlla che il rig sia Humanoid
        }

        Vector3 trunkAxis = Sag(neckBone.position - hips.position);
        Vector3 forwardFlat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);

        Smooth(ref neck, Vector3.Angle(Sag(head.position - neckBone.position), Vector3.up));
        Smooth(ref trunk, Vector3.Angle(trunkAxis, forwardFlat));
        Smooth(ref shoulder, Vector3.Angle(Sag(lowerArm.position - upperArm.position), -trunkAxis));
        // Gomito: angolo interno in 3D, come nella formula del team. Il gomito si apre anche di lato,
        // quindi proiettarlo sul piano sagittale lo farebbe sembrare più teso di quanto sia.
        Smooth(ref elbow, Vector3.Angle(upperArm.position - lowerArm.position, hand.position - lowerArm.position));
        Smooth(ref hip, Interior(spine, upperLeg, lowerLeg));
        Smooth(ref knee, Interior(upperLeg, lowerLeg, foot));
        Smooth(ref ankle, Interior(lowerLeg, foot, toes));

        initialized = true;
    }

    // Mostra i valori nella finestra Game (sul PC). Non compare dentro al visore.
    void OnGUI()
    {
        if (!showOnScreen) return;
        GUI.Box(new Rect(10, 10, 220, 170), "Angoli (gradi)");
        string t = $"Collo {neck:F0}\nTronco {trunk:F0}\nSpalla {shoulder:F0}\nGomito {elbow:F0}\nAnca {hip:F0}\nGinocchio {knee:F0}\nCaviglia {ankle:F0}";
        GUI.Label(new Rect(20, 35, 200, 140), t);
    }
}