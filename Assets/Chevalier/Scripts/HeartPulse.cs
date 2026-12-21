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
    MaterialPropertyBlock mpb;
    static readonly int idBeat = Shader.PropertyToID("_BeatTime"), idGlow = Shader.PropertyToID("_Glow"), idRune = Shader.PropertyToID("_Rune");

    void Start()
    {
        if (beatTransform) baseScale = beatTransform.localScale;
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
        float g = glow * (1f + surge);
        if (mpb == null) mpb = new MaterialPropertyBlock();
        if (renderers != null)
            foreach (var r in renderers)
            {
                if (!r) continue;
                r.GetPropertyBlock(mpb);
                mpb.SetFloat(idBeat, beatTime);
                mpb.SetFloat(idGlow, g);
                mpb.SetFloat(idRune, rune * (1f + surge * 0.5f));
                r.SetPropertyBlock(mpb);
            }
        if (beatLight) beatLight.intensity = lightIntensity * g * (0.4f + Beat * 0.9f);
        if (beatTransform) beatTransform.localScale = baseScale * scaleMul * (1f + Beat * beatScale * (1f + surge * 0.5f));
    }
}
