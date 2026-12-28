using UnityEngine;

// Sposta mani e piedi del manichino usando l'IK integrato di Unity per scheletri Humanoid.
// Le mani dipendono dall'attività (Hand Mode, impostato da ActivityManager):
//  - Keyboard: entrambe sulla tastiera (punti HandTarget);
//  - Mouse: sinistra sulla tastiera, destra sul mouse;
//  - Rest: entrambe appoggiate sul piano, vicino al bordo (lettura).
// Nell'attività Mouse il gomito destro è guidato verso il basso, così non oscilla con l'animazione.
// I piedi, con Auto Foot Placement attivo, seguono una regola realistica:
// la coscia resta appoggiata sulla seduta e la gamba scende dal ginocchio.
//  - se la gamba arriva al pavimento, il piede si appoggia;
//  - se la seduta è troppo alta, il piede resta sospeso e viene misurata la distanza dal pavimento;
//  - se la seduta è troppo bassa, viene misurato di quanto (le ginocchia salgono).
// Richiede "IK Pass" attivo sul layer dell'Animator Controller.
[RequireComponent(typeof(Animator))]
public class MannequinIK : MonoBehaviour
{
    public enum HandMode { Keyboard, Mouse, Rest }

    [Header("Attività (impostata da ActivityManager)")]
    public HandMode handMode = HandMode.Keyboard;

    [Header("Punti di appoggio delle mani")]
    public Transform leftHandTarget;
    public Transform rightHandTarget;

    [Header("Mouse")]
    [Tooltip("Il mouse sulla scrivania (Mouse): la mano destra ci va sopra nell'attività Mouse.")]
    public Transform mouse;
    [Tooltip("Posizione del polso rispetto al mouse (metri): X a destra, Y sopra la superficie, Z in avanti (negativo = verso il manichino).")]
    public Vector3 mouseHandOffset = new Vector3(0f, 0.03f, -0.05f);
    [Tooltip("Nell'attività Mouse il gomito destro si piega sempre verso il basso e un po' in fuori, come con il braccio rilassato: così non oscilla con l'animazione di digitazione.")]
    public bool steadyMouseElbow = true;

    [Header("Mani a riposo (lettura)")]
    [Tooltip("Il piano della scrivania (Desk_Top): le mani si appoggiano vicino al suo bordo.")]
    public Transform restSurface;
    [Tooltip("Distanza di ogni mano dal centro del corpo, a scala 1 (metri).")]
    public float restSpread = 0.17f;
    [Tooltip("Distanza delle mani dal bordo del piano (metri).")]
    public float restInset = 0.06f;
    [Tooltip("Altezza del polso sopra il piano (metri).")]
    public float restLift = 0.03f;
    [Tooltip("Secondi con cui le mani raggiungono la nuova posizione quando cambia l'attività (0 = subito).")]
    public float handBlendTime = 0.12f;

    [Header("Punti dei piedi (usati solo se Auto Foot Placement è spento)")]
    public Transform leftFootTarget;
    public Transform rightFootTarget;

    [Header("Intensità (0 = animazione originale, 1 = target raggiunto)")]
    [Range(0f, 1f)] public float handWeight = 1f;
    [Range(0f, 1f)] public float footWeight = 1f;

    [Header("Orientamento")]
    public bool matchFootRotation = true;   // piede piatto
    public bool matchHandRotation = false;  // di solito lasciare disattivato

    [Header("Piedi automatici")]
    public bool autoFootPlacement = true;
    [Tooltip("Altezza della superficie sotto i piedi (metri). 0 = pavimento.")]
    public float floorY = 0f;
    [Tooltip("Altezza della caviglia dalla superficie, con il manichino a scala 1 (metri).")]
    public float ankleHeight = 0.09f;
    [Tooltip("Quanto il ginocchio sta più in basso dell'anca, a scala 1 (metri): la coscia scende leggermente verso il ginocchio.")]
    public float kneeDrop = 0.04f;
    [Tooltip("Metri in più davanti al ginocchio, a scala 1 (0 = piede sotto il ginocchio).")]
    public float footForwardOffset = 0f;

    [Header("Risultato (sola lettura)")]
    [Tooltip("Quanto il piede sinistro resta sospeso sopra la superficie (metri). 0 = appoggiato.")]
    public float leftFootGap;
    [Tooltip("Quanto il piede destro resta sospeso sopra la superficie (metri). 0 = appoggiato.")]
    public float rightFootGap;

    [Tooltip("Seduta rispetto alle gambe, piede sinistro (metri): positivo = troppo alta, negativo = troppo bassa.")]
    public float leftSeatError;
    [Tooltip("Seduta rispetto alle gambe, piede destro (metri): positivo = troppo alta, negativo = troppo bassa.")]
    public float rightSeatError;

    // Il piede più lontano dalla superficie (metri).
    public float MaxFootGap { get { return Mathf.Max(leftFootGap, rightFootGap); } }

    // Quanto la seduta è più alta (positivo) o più bassa (negativo) di quella adatta alle gambe (metri).
    public float SeatHeightError { get { return (leftSeatError + rightSeatError) / 2f; } }

    Animator animator;
    Vector3 leftHandPos, rightHandPos;
    bool leftReady, rightReady;
    float elbowGuide;   // 0 = gomito libero (segue l'animazione), 1 = gomito guidato (attività Mouse)

    // Punto verso cui si piega il gomito nell'attività Mouse, a scala 1 (metri):
    // sotto la linea spalla-mano e un po' verso l'esterno.
    const float ElbowDrop = 0.3f;
    const float ElbowOut = 0.1f;

    void Awake()
    {
        animator = GetComponent<Animator>();
    }

    // Chiamato da Unity durante l'aggiornamento dell'Animator (serve IK Pass attivo).
    void OnAnimatorIK(int layerIndex)
    {
        ApplyHands();

        if (autoFootPlacement)
        {
            leftSeatError = AutoFoot(AvatarIKGoal.LeftFoot, AvatarIKHint.LeftKnee,
                HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            rightSeatError = AutoFoot(AvatarIKGoal.RightFoot, AvatarIKHint.RightKnee,
                HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            leftFootGap = Mathf.Max(0f, leftSeatError);
            rightFootGap = Mathf.Max(0f, rightSeatError);
        }
        else
        {
            Apply(AvatarIKGoal.LeftFoot, leftFootTarget, footWeight, matchFootRotation);
            Apply(AvatarIKGoal.RightFoot, rightFootTarget, footWeight, matchFootRotation);
            leftFootGap = 0f;
            rightFootGap = 0f;
            leftSeatError = 0f;
            rightSeatError = 0f;
        }
    }

    // Calcola dove va il piede. Restituisce quanto la seduta è più alta (positivo)
    // o più bassa (negativo) di quella adatta alle gambe (metri).
    float AutoFoot(AvatarIKGoal goal, AvatarIKHint hint,
                   HumanBodyBones upperLegBone, HumanBodyBones lowerLegBone, HumanBodyBones footBone)
    {
        Transform upper = animator.GetBoneTransform(upperLegBone);  // anca
        Transform lower = animator.GetBoneTransform(lowerLegBone);  // ginocchio
        Transform foot = animator.GetBoneTransform(footBone);       // caviglia
        if (upper == null || lower == null || foot == null) return 0f;

        float s = transform.lossyScale.y;
        float thigh = Vector3.Distance(upper.position, lower.position);
        float shin = Vector3.Distance(lower.position, foot.position);
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;

        // Ginocchio: la coscia appoggia sulla seduta e scende di poco verso il ginocchio.
        float drop = Mathf.Min(kneeDrop * s, thigh * 0.5f);
        float horizontal = Mathf.Sqrt(Mathf.Max(0f, thigh * thigh - drop * drop));
        Vector3 knee = upper.position + forward * horizontal;
        knee.y = upper.position.y - drop;

        float ankleOnSurface = floorY + ankleHeight * s;
        float hangingAnkle = knee.y - shin;   // caviglia con la gamba verticale sotto il ginocchio

        Vector3 target = knee + forward * (footForwardOffset * s);
        float seatError = hangingAnkle - ankleOnSurface;
        if (seatError > 0f)
        {
            // Seduta troppo alta: la gamba non arriva, il piede resta sospeso.
            target.y = hangingAnkle;
        }
        else
        {
            // La gamba arriva: il piede si appoggia (se la seduta è bassa il ginocchio sale).
            target.y = ankleOnSurface;
        }

        animator.SetIKPositionWeight(goal, footWeight);
        animator.SetIKPosition(goal, target);

        animator.SetIKRotationWeight(goal, matchFootRotation ? footWeight : 0f);
        if (matchFootRotation) animator.SetIKRotation(goal, Quaternion.LookRotation(forward, Vector3.up));

        // Indica a Unity che il ginocchio deve piegarsi in avanti e verso l'alto.
        animator.SetIKHintPositionWeight(hint, footWeight);
        animator.SetIKHintPosition(hint, knee + (forward + Vector3.up) * (0.2f * s));

        return seatError;
    }

    // Punto in cui va il polso destro per usare il mouse.
    // Lo usa anche ErgoEvaluator per misurare la zona di raggiungibilità del mouse.
    public Vector3 MouseHandTarget()
    {
        if (mouse == null) return transform.position;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);
        Vector3 top = mouse.position;
        top.y = TopY(mouse) + mouseHandOffset.y;
        return top + right * mouseHandOffset.x + forward * mouseHandOffset.z;
    }

    // Altezza della superficie superiore di un oggetto: dalla sua forma se ha un Renderer, altrimenti dalla scala.
    static float TopY(Transform t)
    {
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.max.y : t.position.y + t.lossyScale.y / 2f;
    }

    // Bordo del piano verso il manichino (asse Z).
    static float NearEdgeZ(Transform t)
    {
        Renderer r = t.GetComponent<Renderer>();
        return r != null ? r.bounds.min.z : t.position.z - t.lossyScale.z / 2f;
    }

    // Mani in base all'attività. Quando l'attività cambia, le mani si spostano in modo graduale.
    void ApplyHands()
    {
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 right = Vector3.Cross(Vector3.up, forward);

        // Di base le mani stanno sulla tastiera (punti HandTarget).
        bool hasLeft = leftHandTarget != null;
        bool hasRight = rightHandTarget != null;
        Vector3 leftGoal = hasLeft ? leftHandTarget.position : Vector3.zero;
        Vector3 rightGoal = hasRight ? rightHandTarget.position : Vector3.zero;
        Transform leftRotation = leftHandTarget;
        Transform rightRotation = rightHandTarget;

        if (handMode == HandMode.Mouse && mouse != null)
        {
            // Sinistra sulla tastiera, destra sul mouse.
            rightGoal = MouseHandTarget();
            hasRight = true;
            rightRotation = null;
        }
        else if (handMode == HandMode.Rest && restSurface != null)
        {
            // Entrambe appoggiate sul piano, vicino al bordo, ai lati del corpo.
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null)
            {
                float s = transform.lossyScale.y;
                Vector3 center = new Vector3(hips.position.x, TopY(restSurface) + restLift, NearEdgeZ(restSurface) + restInset);
                leftGoal = center - right * (restSpread * s);
                rightGoal = center + right * (restSpread * s);
                hasLeft = true;
                hasRight = true;
                leftRotation = null;
                rightRotation = null;
            }
        }

        float k = handBlendTime > 0f ? 1f - Mathf.Exp(-Time.deltaTime / handBlendTime) : 1f;
        MoveHand(AvatarIKGoal.LeftHand, hasLeft, leftGoal, leftRotation, ref leftHandPos, ref leftReady, k);
        MoveHand(AvatarIKGoal.RightHand, hasRight, rightGoal, rightRotation, ref rightHandPos, ref rightReady, k);
        SteadyMouseElbow(right, k);
    }

    // Nell'attività Mouse la mano destra sta lontana dal punto in cui la mette l'animazione di digitazione:
    // senza una guida, il gomito segue l'animazione e oscilla su e giù anche con la mano ferma sul mouse.
    // La guida sceglie solo da che parte si piega il gomito (in basso e un po' in fuori): l'angolo
    // del gomito e l'altezza del mouse rispetto al gomito non cambiano. Entra e esce in modo graduale.
    void SteadyMouseElbow(Vector3 right, float k)
    {
        float target = steadyMouseElbow && handMode == HandMode.Mouse && mouse != null ? 1f : 0f;
        elbowGuide = Mathf.Lerp(elbowGuide, target, k);

        Transform shoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        if (elbowGuide < 0.001f || shoulder == null || !rightReady)
        {
            animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, 0f);
            return;
        }

        float s = transform.lossyScale.y;
        Vector3 middle = (shoulder.position + rightHandPos) * 0.5f;
        Vector3 hint = middle - Vector3.up * (ElbowDrop * s) + right * (ElbowOut * s);
        animator.SetIKHintPositionWeight(AvatarIKHint.RightElbow, elbowGuide * handWeight);
        animator.SetIKHintPosition(AvatarIKHint.RightElbow, hint);
    }

    // Avvicina la mano al punto di arrivo e la porta lì con l'IK. rotationSource: da dove copiare
    // la rotazione della mano (solo se Match Hand Rotation è attivo); null = rotazione libera.
    void MoveHand(AvatarIKGoal goal, bool has, Vector3 target, Transform rotationSource,
                  ref Vector3 position, ref bool ready, float k)
    {
        if (!has)
        {
            animator.SetIKPositionWeight(goal, 0f);
            animator.SetIKRotationWeight(goal, 0f);
            ready = false;
            return;
        }

        position = ready ? Vector3.Lerp(position, target, k) : target;
        ready = true;
        animator.SetIKPositionWeight(goal, handWeight);
        animator.SetIKPosition(goal, position);

        bool rotate = matchHandRotation && rotationSource != null;
        animator.SetIKRotationWeight(goal, rotate ? handWeight : 0f);
        if (rotate) animator.SetIKRotation(goal, rotationSource.rotation);
    }

    void Apply(AvatarIKGoal goal, Transform target, float weight, bool matchRotation)
    {
        if (target == null)
        {
            animator.SetIKPositionWeight(goal, 0f);
            animator.SetIKRotationWeight(goal, 0f);
            return;
        }

        animator.SetIKPositionWeight(goal, weight);
        animator.SetIKPosition(goal, target.position);

        animator.SetIKRotationWeight(goal, matchRotation ? weight : 0f);
        if (matchRotation)
        {
            animator.SetIKRotation(goal, target.rotation);
        }
    }
}