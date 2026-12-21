using UnityEngine;

/// <summary>
/// Le bras gauche mécanique du joueur (vue à la première personne). Caché en jeu normal, il apparaît
/// pour le coup de grâce : il plonge dans la poitrine du chevalier, arrache le cœur et le broie.
/// Les phalanges se plient autour de leur axe Y local (vers la paume, +X).
/// </summary>
public class MechArm : MonoBehaviour
{
    public Transform root;                 // coude (enfant de la caméra principale)
    public Transform palm;                 // os de la paume : le cœur arraché s'y accroche
    public Transform[] fingers;            // 4 doigts x 3 phalanges, dans l'ordre Doigt0_0, Doigt0_1, ...
    public Transform[] thumb;              // 3 phalanges
    public HeartPulse pulse;
    public Vector3 palmOffset = new Vector3(0.045f, 0f, 0.355f);   // centre de la prise, dans le repère du bras

    [Range(0f, 1f)] public float curl;
    static readonly float[] CurlMax = { 70f, 85f, 60f };

    public bool Visible => root && root.gameObject.activeSelf;

    [Header("Repos (jeu normal)")]
    [Tooltip("Le bras reste visible en bas à gauche de l'écran hors coup de grâce.")]
    public bool showAtRest = true;
    [Tooltip("Vrai pendant le coup de grâce : HeartFinisher pilote le bras.")]
    public bool driven;
    public Vector3 restGrab = new Vector3(-0.25f, -0.27f, 0.36f);   // centre de la prise au repos, repère caméra
    public Vector3 restForward = new Vector3(0.3f, 0.12f, 1f);
    [Range(0f, 1f)] public float restCurl = 0.85f;   // poing serré au repos

    Quaternion[] fBind, tBind;
    bool snapped;

    void Awake()
    {
        fBind = new Quaternion[fingers != null ? fingers.Length : 0];
        for (int i = 0; i < fBind.Length; i++) fBind[i] = fingers[i] ? fingers[i].localRotation : Quaternion.identity;
        tBind = new Quaternion[thumb != null ? thumb.Length : 0];
        for (int i = 0; i < tBind.Length; i++) tBind[i] = thumb[i] ? thumb[i].localRotation : Quaternion.identity;
        Show(showAtRest);
    }

    void RestPose()
    {
        if (!root || !root.parent) return;
        float t = Time.time;
        Vector3 bob = new Vector3(Mathf.Sin(t * 1.1f) * 0.004f, Mathf.Sin(t * 2.2f) * 0.005f, 0f);
        Quaternion q = Quaternion.LookRotation(restForward.normalized, Vector3.up);
        Vector3 p = restGrab + bob - q * palmOffset;
        if (!snapped) { root.localPosition = p; root.localRotation = q; snapped = true; }
        else
        {
            float k = 1f - Mathf.Exp(-7f * Time.unscaledDeltaTime);
            root.localPosition = Vector3.Lerp(root.localPosition, p, k);
            root.localRotation = Quaternion.Slerp(root.localRotation, q, k);
        }
        curl = Mathf.MoveTowards(curl, restCurl, Time.unscaledDeltaTime * 2f);
    }

    public void Show(bool on)
    {
        if (root) root.gameObject.SetActive(on);
    }

    /// <summary>Place le bras pour que le centre de la prise arrive sur un point du monde.</summary>
    public void Reach(Vector3 grabPoint, Vector3 forward, Vector3 up)
    {
        Quaternion q = Quaternion.LookRotation(forward, up);
        root.rotation = q;
        root.position = grabPoint - q * palmOffset;
    }

    void LateUpdate()
    {
        if (!Visible) return;
        if (!driven) RestPose();
        float tremble = Mathf.Sin(Time.unscaledTime * 53f) * 2f * curl * curl;
        if (fingers != null)
            for (int i = 0; i < fingers.Length; i++)
            {
                if (!fingers[i]) continue;
                int seg = i % 3, f = i / 3;
                float spread = (f - 1.5f) * -4f * (1f - curl);
                fingers[i].localRotation = fBind[i] * Quaternion.Euler(0f, curl * CurlMax[seg] + (seg == 0 ? tremble : 0f), seg == 0 ? spread : 0f);
            }
        if (thumb != null)
            for (int i = 0; i < thumb.Length; i++)
                if (thumb[i]) thumb[i].localRotation = tBind[i] * Quaternion.Euler(curl * (i == 0 ? 25f : 40f), 0f, 0f);
    }
}
