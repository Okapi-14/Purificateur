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

    Quaternion[] fBind, tBind;

    void Awake()
    {
        fBind = new Quaternion[fingers != null ? fingers.Length : 0];
        for (int i = 0; i < fBind.Length; i++) fBind[i] = fingers[i] ? fingers[i].localRotation : Quaternion.identity;
        tBind = new Quaternion[thumb != null ? thumb.Length : 0];
        for (int i = 0; i < tBind.Length; i++) tBind[i] = thumb[i] ? thumb[i].localRotation : Quaternion.identity;
        Show(false);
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
