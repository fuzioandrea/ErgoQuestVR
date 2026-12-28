using UnityEngine;
using UnityEngine.InputSystem;

// Camera per la modalità PC: gira attorno al manichino.
//  - Tasto destro del mouse tenuto premuto + movimento del mouse: ruota la vista.
//  - Rotella: avvicina o allontana.
//  - Tasti 1, 2, 3, 4: lato destro, tre quarti da dietro, da dietro, lato sinistro.
// Durante il confronto prima/dopo guarda un punto fisso tra le due postazioni (Focus).
// Va messo sulla camera PC Camera.
public class PcCameraController : MonoBehaviour
{
    [Header("Centro della vista")]
    [Tooltip("Il manichino (YBot): la camera guarda il suo bacino.")]
    public Animator mannequin;
    public Vector3 pivotOffset = new Vector3(0f, 0.15f, 0f);

    [Header("Vista iniziale")]
    [Tooltip("-90 = lato destro del manichino, 0 = da dietro, 90 = lato sinistro.")]
    public float yaw = -90f;
    public float pitch = 15f;
    public float distance = 2.4f;

    [Header("Comandi")]
    [Tooltip("Gradi di rotazione per ogni pixel di movimento del mouse.")]
    public float rotateSpeed = 0.25f;
    [Tooltip("Variazione della distanza per ogni scatto della rotella (0.1 = 10%).")]
    public float zoomStep = 0.1f;
    public float minDistance = 0.8f;
    public float maxDistance = 6f;

    bool focused;
    Vector3 focusPoint;
    float savedYaw, savedPitch, savedDistance;

    // Inquadra un punto fisso (per esempio il centro tra le due postazioni del confronto).
    public void Focus(Vector3 point, float newDistance, float newYaw, float newPitch)
    {
        if (!focused)
        {
            savedYaw = yaw;
            savedPitch = pitch;
            savedDistance = distance;
        }
        focused = true;
        focusPoint = point;
        distance = Mathf.Clamp(newDistance, minDistance, maxDistance);
        yaw = newYaw;
        pitch = newPitch;
    }

    // Torna a girare attorno al manichino, con la vista di prima.
    public void ClearFocus()
    {
        if (!focused) return;
        focused = false;
        yaw = savedYaw;
        pitch = savedPitch;
        distance = savedDistance;
    }

    void LateUpdate()
    {
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            if (mouse.rightButton.isPressed)
            {
                Vector2 d = mouse.delta.ReadValue();
                yaw += d.x * rotateSpeed;
                pitch = Mathf.Clamp(pitch - d.y * rotateSpeed, -10f, 80f);
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (scroll > 0f) distance *= 1f - zoomStep;
            else if (scroll < 0f) distance *= 1f + zoomStep;
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
        }

        Keyboard kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.digit1Key.wasPressedThisFrame) SetView(-90f, 15f);
            if (kb.digit2Key.wasPressedThisFrame) SetView(-45f, 20f);
            if (kb.digit3Key.wasPressedThisFrame) SetView(0f, 20f);
            if (kb.digit4Key.wasPressedThisFrame) SetView(90f, 15f);
        }

        Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
        transform.rotation = rotation;
        transform.position = Pivot() + rotation * new Vector3(0f, 0f, -distance);
    }

    void SetView(float newYaw, float newPitch)
    {
        yaw = newYaw;
        pitch = newPitch;
    }

    Vector3 Pivot()
    {
        if (focused) return focusPoint;
        if (mannequin != null)
        {
            Transform hips = mannequin.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null) return hips.position + pivotOffset;
        }
        return new Vector3(0f, 1f, 1.6f) + pivotOffset;
    }
}