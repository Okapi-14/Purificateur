using UnityEngine;

/// <summary>
/// Le battement du cœur mécanique : fait courir les pulsations bleues dans les veines (shader Armure),
/// fait battre le cœur lui-même et sa lumière. Le retard de l'onde dépend de la distance au cœur,
/// rangée dans l'alpha des couleurs de sommets à l'export.
/// </summary>
public class HeartPulse : MonoBehaviour
{
    public Renderer[] renderers;
    [Tooltip("Battements par minute.")] public float bpm = 46f;
    [Tooltip("Intensité générale des veines.")] public float glow = 1f;
    [Tooltip("Lueur de la gorge de l'épée (0 en phase 1).")] public float rune;
    public Light beatLight;
    public float lightIntensity = 2.5f;
    public Transform beatTransform;
    public float beatScale = 0.07f;
    [Tooltip("Le cœur se contracte quand la main du purificateur se referme dessus.")] public float scaleMul = 1f;

    public float Beat { get; private set; }
    public float BeatTime => beatTime;

    float beatTime, surge;
    Vector3 baseScale = Vector3.one;

    [Header("Signal d'attaque (diégétique)")]
    [Tooltip("0..1 : les veines virent vers tellColor pendant l'armé d'une attaque (rouge = esquiver, blanc = parer).")]
    public float tell;
    [ColorUsage(false, true)] public Color tellColor = new Color(4f, 0.25f, 0.15f);
    Color[] baseVein;
    Color baseLight;
    static readonly int idVein = Shader.PropertyToID("_VeinColor");
    MaterialPropertyBlock mpb;
    static readonly int idBeat = Shader.PropertyToID("_BeatTime"), idGlow = Shader.PropertyToID("_Glow"), idRune = Shader.PropertyToID("_Rune");

    void Start()
    {
        if (beatTransform) baseScale = beatTransform.localScale;
        if (beatLight) baseLight = beatLight.color;
        if (renderers != null)
        {
            baseVein = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                var m = renderers[i] ? renderers[i].sharedMaterial : null;
                baseVein[i] = m && m.HasProperty(idVein) ? m.GetColor(idVein) : Color.clear;
            }
        }
    }

    /// <summary>Emballement passager (phase, nova, empoignade, coup final).</summary>
    public void Surge(float amount) { surge = Mathf.Max(surge, amount); }

    public static float BeatShape(float x)
    {
        x -= Mathf.Floor(x);
        float b = Mathf.Exp(-x * 14f);
        if (x > 0.22f) b += 0.55f * Mathf.Exp(-(x - 0.22f) * 14f);
        return b;
    }

    void LateUpdate()
    {
        float dt = Time.deltaTime;
        beatTime += dt * bpm / 60f;
        surge = Mathf.MoveTowards(surge, 0f, Time.unscaledDeltaTime * 1.2f);
        Beat = BeatShape(beatTime);
        float tl = Mathf.Clamp01(tell);
        float g = glow * (1f + surge) * (1f + tl * 0.8f);
        if (mpb == null) mpb = new MaterialPropertyBlock();
        if (renderers != null)
            for (int i = 0; i < renderers.Length; i++)
            {
                var r = renderers[i];
                if (!r) continue;
                r.GetPropertyBlock(mpb);
                if (baseVein != null && i < baseVein.Length && baseVein[i].a > 0f)
                    mpb.SetColor(idVein, Color.Lerp(baseVein[i], tellColor, tl));
                mpb.SetFloat(idBeat, beatTime);
                mpb.SetFloat(idGlow, g);
                mpb.SetFloat(idRune, rune * (1f + surge * 0.5f));
                r.SetPropertyBlock(mpb);
            }
        if (beatLight)
        {
            beatLight.intensity = lightIntensity * g * (0.4f + Beat * 0.9f);
            beatLight.color = Color.Lerp(baseLight, tellColor.maxColorComponent > 0f ? tellColor / tellColor.maxColorComponent : baseLight, tl);
        }
        if (beatTransform) beatTransform.localScale = baseScale * scaleMul * (1f + Beat * beatScale * (1f + surge * 0.5f));
    }
}
