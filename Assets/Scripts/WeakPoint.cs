using UnityEngine;

/// <summary>
/// The boss "heart": a glowing, beating core. It hums (3D sound) so the player can find it by ear.
/// The boss moves it between sockets (one per phase) and exposes it when its posture breaks.
/// </summary>
public class WeakPoint : MonoBehaviour
{
    public Collider col;
    public Light glow;
    public AudioSource hum;
    public Transform visual;
    public bool targetable = true;

    public bool Targetable => targetable && gameObject.activeInHierarchy;

    Transform travelTarget;
    Vector3 travelFrom, travelLocalTo;
    float travelT = 1f, travelDur;
    float baseIntensity;
    Vector3 baseLocalScale = Vector3.one;
    bool scaleKnown;

    void Start()
    {
        baseIntensity = glow ? glow.intensity : 3f;
        if (hum)
        {
            hum.clip = SoundBank.Get("hum");
            hum.loop = true;
            hum.Play();
        }
    }

    void OnEnable()
    {
        if (hum && hum.clip && !hum.isPlaying) hum.Play();
    }

    /// <summary>Fly to a parent transform (socket) at a local offset, then stick to it.</summary>
    public void MoveTo(Transform parent, Vector3 localPos, float duration, bool targetableDuring)
    {
        if (!scaleKnown) { baseLocalScale = transform.localScale; scaleKnown = true; }
        travelFrom = transform.position;
        travelTarget = parent;
        travelLocalTo = localPos;
        travelDur = Mathf.Max(0.01f, duration);
        travelT = 0f;
        targetable = targetableDuring;
        transform.SetParent(null, true);
    }

    void Update()
    {
        if (travelT < 1f)
        {
            travelT += Time.deltaTime / travelDur;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(travelT));
            Vector3 to = travelTarget.TransformPoint(travelLocalTo);
            Vector3 mid = (travelFrom + to) * 0.5f + Vector3.up * Vector3.Distance(travelFrom, to) * 0.25f;
            Vector3 a = Vector3.Lerp(travelFrom, mid, k), b = Vector3.Lerp(mid, to, k);
            transform.position = Vector3.Lerp(a, b, k);
            if (travelT >= 1f)
            {
                transform.SetParent(travelTarget, false);
                transform.localScale = baseLocalScale;   // sinon l'échelle du parent (géant x4,5) se cumule à chaque déplacement
                transform.localPosition = travelLocalTo;
                targetable = true;
            }
        }

        // Heartbeat: two pulses per second.
        float beatT = Time.time % 1f;
        float beat = Mathf.Exp(-beatT * 10f) + 0.6f * (beatT > 0.22f ? Mathf.Exp(-(beatT - 0.22f) * 10f) : 0f);
        if (visual)
        {
            visual.localScale = Vector3.one * (1f + beat * 0.18f);
            visual.Rotate(0f, 70f * Time.deltaTime, 0f, Space.Self);
        }
        if (glow) glow.intensity = baseIntensity * (0.7f + beat * 0.6f);
    }
}
