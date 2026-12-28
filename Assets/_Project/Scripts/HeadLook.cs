using UnityEngine;

// Fa guardare il monitor al manichino e misura lo sguardo.
//  - Calcola di quanti gradi lo sguardo scende (o sale) dagli occhi al centro dello schermo
//    e la distanza occhi-schermo.
//  - Piega il collo in avanti o indietro di una parte di quella inclinazione (il resto lo fanno gli occhi),
//    così l'angolo del collo cambia con l'altezza del monitor.
// Modello semplificato e provvisorio: i parametri vanno validati con gli esperti.
// Gira prima di AngleCalculator, così gli angoli vengono misurati dopo la piega del collo.
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(Animator))]
public class HeadLook : MonoBehaviour
{
    [Header("Riferimenti")]
    [Tooltip("Il punto da guardare: lo schermo del monitor (Monitor_Screen).")]
    public Transform target;

    [Header("Modello dello sguardo (valori provvisori)")]
    [Tooltip("Inclinazione dello sguardo verso il basso (gradi) per cui la posa dell'animazione è naturale.")]
    public float referenceGazeDeg = 10f;
    [Tooltip("Parte della variazione dello sguardo fatta dal collo (il resto la fanno gli occhi).")]
    [Range(0f, 1f)] public float neckShare = 0.5f;
    [Tooltip("Massima piega del collo aggiunta all'animazione (gradi).")]
    public float maxNeckDeltaDeg = 35f;
    [Tooltip("Occhi sopra l'articolazione della testa, a scala 1 (metri).")]
    public float eyeUp = 0.07f;
    [Tooltip("Occhi davanti all'articolazione della testa, a scala 1 (metri).")]
    public float eyeForward = 0.09f;

    [Header("Risultato (sola lettura)")]
    [Tooltip("Gradi dello sguardo verso il basso (negativo = verso l'alto).")]
    public float gazeDownDeg;
    [Tooltip("Distanza dagli occhi al centro dello schermo (cm).")]
    public float eyeToScreenCm;
    [Tooltip("Posizione stimata degli occhi (metri).")]
    public Vector3 eyePosition;

    Animator animator;

    void Awake()
    {
        animator = GetComponent<Animator>();
    }

    void LateUpdate()
    {
        if (target == null || animator == null) return;

        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        if (head == null || neck == null) return;

        float s = transform.lossyScale.y;
        Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
        Vector3 eye = head.position + Vector3.up * (eyeUp * s) + forward * (eyeForward * s);
        eyePosition = eye;

        Vector3 toTarget = target.position - eye;
        float horizontal = Vector3.ProjectOnPlane(toTarget, Vector3.up).magnitude;
        gazeDownDeg = Mathf.Atan2(-toTarget.y, horizontal) * Mathf.Rad2Deg;
        eyeToScreenCm = toTarget.magnitude * 100f;

        // Piega del collo: positivo = in avanti (testa china), negativo = indietro.
        float delta = Mathf.Clamp((gazeDownDeg - referenceGazeDeg) * neckShare, -maxNeckDeltaDeg, maxNeckDeltaDeg);
        neck.rotation = Quaternion.AngleAxis(delta, transform.right) * neck.rotation;
    }
}