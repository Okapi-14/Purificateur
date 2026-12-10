using UnityEngine;

/// <summary>
/// Camera juice: trauma-based shake, recoil kicks, roll (wallrun) and FOV kicks.
/// Sits on the main camera, child of the camera holder (which handles pitch).
/// </summary>
public class CameraFX : MonoBehaviour
{
    public Camera cam;
    public float speedFov;

    float trauma;
    Vector3 kick;
    float roll, rollTarget;
    float fovKick;

    public void Shake(float amount) { trauma = Mathf.Clamp01(trauma + amount); }
    public void Kick(Vector3 eulerDegrees) { kick += eulerDegrees; }
    public void SetRoll(float degrees) { rollTarget = degrees; }
    public void FovKick(float degrees) { fovKick = Mathf.Max(fovKick, degrees); }

    void LateUpdate()
    {
        float dt = Time.unscaledDeltaTime;
        trauma = Mathf.Max(0f, trauma - dt * 1.5f);
        float s = trauma * trauma;
        float t = Time.unscaledTime * 22f;
        Vector3 shake = new Vector3(
            Mathf.PerlinNoise(t, 0.3f) - 0.5f,
            Mathf.PerlinNoise(0.7f, t) - 0.5f,
            Mathf.PerlinNoise(t, t * 0.5f) - 0.5f) * (s * 9f);

        kick = Vector3.Lerp(kick, Vector3.zero, 1f - Mathf.Exp(-11f * dt));
        roll = Mathf.Lerp(roll, rollTarget, 1f - Mathf.Exp(-9f * dt));
        transform.localRotation = Quaternion.Euler(kick + shake + new Vector3(0f, 0f, roll));
        transform.localPosition = new Vector3(shake.y, shake.x, 0f) * 0.01f;

        fovKick = Mathf.Lerp(fovKick, 0f, 1f - Mathf.Exp(-5f * dt));
        float baseFov = GameManager.I ? GameManager.I.fov : 90f;
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, baseFov + speedFov + fovKick, 1f - Mathf.Exp(-14f * dt));
    }
}
