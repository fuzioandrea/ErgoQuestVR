using UnityEngine;

// Mostra in Game alcune misure (in centimetri) per capire come è seduto il manichino
// rispetto a seduta, piano della scrivania e mani, e quanto sono lunghe le sue gambe.
// Serve solo per calibrare.
[RequireComponent(typeof(Animator))]
public class GeometryReadout : MonoBehaviour
{
    [Header("Riferimenti")]
    public Transform chairSeat;   // ChairSeat
    public Transform deskTop;     // Desk_Top
    public Transform handTarget;  // HandTarget_R

    public bool show = true;

    Animator animator;
    ProfileApplier profileApplier;
    HeadLook headLook;

    void Awake()
    {
        animator = GetComponent<Animator>();
        profileApplier = GetComponent<ProfileApplier>();
        headLook = GetComponent<HeadLook>();
    }

    void OnGUI()
    {
        if (!show || chairSeat == null || deskTop == null || handTarget == null) return;

        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        Transform hipJoint = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform knee = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform ankle = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        Transform shoulder = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform elbow = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        if (hips == null || hipJoint == null || knee == null || ankle == null ||
            shoulder == null || elbow == null || hand == null) return;

        float seatTop = chairSeat.position.y + chairSeat.lossyScale.y / 2f;
        float deskSurface = deskTop.position.y + deskTop.lossyScale.y / 2f;

        float upperArm = Vector3.Distance(shoulder.position, elbow.position);
        float foreArm = Vector3.Distance(elbow.position, hand.position);
        float thigh = Vector3.Distance(hipJoint.position, knee.position);
        float shin = Vector3.Distance(knee.position, ankle.position);

        Vector3 toHand = handTarget.position - shoulder.position;
        float forward = Vector3.Dot(toHand, transform.forward);

        string shinRatio = "n.d.";
        string eyeLine = "Occhi sopra la seduta: n.d.";
        float statureCm = 0f;
        if (profileApplier != null && profileApplier.profile != null && profileApplier.profile.heightCm > 0f)
        {
            statureCm = profileApplier.profile.heightCm;
            shinRatio = $"{shin * 100f / statureCm * 100f:F1} %";
        }
        if (headLook != null)
        {
            float eyeCm = (headLook.eyePosition.y - seatTop) * 100f;
            eyeLine = statureCm > 0f
                ? $"Occhi sopra la seduta: {eyeCm:F0} (persona reale circa {statureCm * 0.455f:F0})"
                : $"Occhi sopra la seduta: {eyeCm:F0}";
        }

        // In basso a sinistra: la destra dello schermo è occupata dal pannello del gioco.
        float w = 360f;
        float h = 240f;
        float x = 10f;
        float y = Screen.height - h - 10f;
        GUI.Box(new Rect(x, y, w, h), "Misure di calibrazione (cm)");

        string t =
            $"Anche (articolazione) sopra la seduta: {(hipJoint.position.y - seatTop) * 100f:F0}\n" +
            $"Bacino (centro) sopra la seduta: {(hips.position.y - seatTop) * 100f:F0}\n" +
            $"Spalla sopra il piano: {(shoulder.position.y - deskSurface) * 100f:F0}\n" +
            $"Mano davanti alla spalla: {forward * 100f:F0}\n" +
            $"Distanza spalla-mano: {toHand.magnitude * 100f:F0}\n" +
            $"Lunghezza del braccio: {(upperArm + foreArm) * 100f:F0}\n" +
            $"Coscia: {thigh * 100f:F0}   Tibia: {shin * 100f:F0}\n" +
            $"Tibia rispetto alla statura: {shinRatio} (persona reale circa 24-25 %)\n" +
            eyeLine;
        GUI.Label(new Rect(x + 10, y + 28, w - 20, h - 34), t);
    }
}