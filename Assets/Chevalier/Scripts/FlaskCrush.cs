using UnityEngine;

/// <summary>
/// Fiole d'énergie : le bras gauche mécanique sort une mini fiole, la serre jusqu'à ce qu'elle craque
/// (même geste que le cœur broyé du coup de grâce), puis la paume s'ouvre et le fluide s'échappe en
/// lucioles bleues qui tournent autour de l'avant-bras et rentrent dans son noyau.
/// PlayerCombat décide du soin ; ce script ne fait que l'image et le son.
/// Les lucioles suivent des trajectoires calculées dans le repère du bras : elles restent avec lui
/// même quand le joueur court ou dashe.
/// </summary>
[DefaultExecutionOrder(50)]   // après MechArm : les lucioles se placent sur la pose finale du bras
public class FlaskCrush : MonoBehaviour
{
    public MechArm arm;
    public HeartFinisher finisher;
    public Camera cam;
    [Header("Fiole")]
    public Transform vial;                 // enfant du bras, au centre de la prise
    public Transform capTop, capBottom;    // moitiés de la monture, projetées quand elle craque
    public Renderer glass, fluid;
    [Header("Effets")]
    public Material moteMat, shardMat;

    [Header("Rythme (secondes)")]
    public float grabTime = 0.13f;     // le bras plonge chercher la fiole
    public float showTime = 0.34f;     // elle est levée devant les yeux
    public float squeezeTime = 0.46f;  // les doigts se referment
    public float crackTime = 0.6f;     // elle cède
    public float absorbTime = 1.25f;   // durée du flux après le craquage

    [Header("Poses (repère caméra)")]
    public Vector3 showGrab = new Vector3(-0.07f, -0.05f, 0.29f);
    public Vector3 showForward = new Vector3(0.6f, 0.34f, 0.6f);
    public Vector3 absorbGrab = new Vector3(-0.07f, -0.075f, 0.34f);
    public Vector3 absorbForward = new Vector3(0.5f, 0.32f, 0.72f);
    public float absorbRoll = 60f;     // la paume se tourne vers le haut, l'ouverture de l'avant-bras vers les yeux
    public float vialScale = 1.2f;
    [Range(0f, 1f)] public float holdCurl = 0.6f;

    const int Motes = 34, Tail = 6, Shards = 28;
    const int VertsPerMote = 4 + Tail * 2;

    enum S { Off, Raise, Absorb }
    S state = S.Off;
    float t, crackAge = 99f;           // secondes depuis le début du geste, puis depuis le craquage
    bool restoreHidden;
    Vector3 fromPos; Quaternion fromRot; float fromCurl;
    int arrived;

    Mesh mesh;
    MeshRenderer fx;
    Vector3[] verts; Color[] cols;
    Light glow;
    MaterialPropertyBlock mpb;
    static readonly int idGlow = Shader.PropertyToID("_Glow"), idBeat = Shader.PropertyToID("_BeatTime"), idCrack = Shader.PropertyToID("_Crack");

    public bool Ready => arm && arm.root && vial && !(finisher && finisher.Running);

    void Start()
    {
        if (!arm || !arm.root || !vial) { enabled = false; return; }
        mpb = new MaterialPropertyBlock();
        BuildFx();
        ShowVial(false);
    }

    // ------------------------------------------------------------------ commandes (PlayerCombat)

    public void Play()
    {
        state = S.Raise;
        t = 0f;
        restoreHidden = !arm.Visible;
        arm.Show(true);
        arm.driven = true;
        fromPos = arm.root.localPosition; fromRot = arm.root.localRotation; fromCurl = arm.curl;
        if (restoreHidden) Pose(arm.restGrab + Vector3.down * 0.35f, arm.restForward, 0f, out fromPos, out fromRot);
        SoundBank.Play2D("flask_grab", 0.6f);
    }

    /// <summary>Le joueur est touché avant que la fiole ne cède : le bras redescend, la fiole n'est pas perdue.</summary>
    public void Cancel()
    {
        if (state == S.Raise) Release();
    }

    /// <summary>La fiole cède.</summary>
    public void Crack()
    {
        if (state != S.Raise) return;
        state = S.Absorb;
        crackAge = 0f;
        arrived = 0;
        fromPos = arm.root.localPosition; fromRot = arm.root.localRotation; fromCurl = arm.curl;
        glass.enabled = fluid.enabled = false;
        SoundBank.Play2D("flask_crack", 0.95f, Random.Range(0.97f, 1.03f));
        SoundBank.Play2D("flask_heal", 0.8f);
        if (arm.pulse) arm.pulse.Surge(1.5f);
    }

    void Release()
    {
        state = S.Off;
        ShowVial(false);
        if (finisher && finisher.Running) return;   // le coup de grâce a pris le bras
        arm.driven = false;
        if (restoreHidden) arm.Show(false);
    }

    void OnDisable() { if (state != S.Off && arm && arm.root) Release(); }

    // ------------------------------------------------------------------ geste

    void Update()
    {
        if (crackAge < 90f) crackAge += Time.deltaTime;
        if (state == S.Off) return;
        if (finisher && finisher.Running) { Release(); return; }
        t += Time.deltaTime;

        if (state == S.Raise)
        {
            Pose(arm.restGrab + new Vector3(0.05f, -0.34f, -0.06f), arm.restForward, 0f, out var lowPos, out var lowRot);
            if (t < grabTime)
            {
                float k = Smooth(t / grabTime);
                Set(Vector3.Lerp(fromPos, lowPos, k), Quaternion.Slerp(fromRot, lowRot, k));
                arm.curl = Mathf.Lerp(fromCurl, 0.2f, k);
                return;
            }
            if (!vial.gameObject.activeSelf) ShowVial(true);   // hors de l'écran : il la prend à sa ceinture
            float up = EaseOut(Mathf.Clamp01((t - grabTime) / (showTime - grabTime)));
            float sq = Mathf.Clamp01((t - squeezeTime) / (crackTime - squeezeTime));
            Pose(showGrab + new Vector3(0.015f, 0.012f, -0.03f) * sq, showForward, 0f, out var p, out var q);
            p += Random.insideUnitSphere * 0.003f * sq;
            Set(Vector3.Lerp(lowPos, p, up), Quaternion.Slerp(lowRot, q, up));
            arm.curl = Mathf.Lerp(Mathf.Lerp(0.2f, holdCurl, up), holdCurl + 0.12f, sq * sq);
            SetVial(0.9f + 0.35f * Mathf.Sin(t * 22f) + sq * 2.5f, sq);
        }
        else
        {
            // le poing se referme d'un coup, puis la paume s'ouvre vers le ciel et laisse partir le fluide
            float snap = Mathf.Clamp01(crackAge / 0.05f);
            float turn = Smooth(Mathf.Clamp01((crackAge - 0.08f) / 0.32f));
            Pose(absorbGrab, absorbForward, absorbRoll, out var p, out var q);
            Vector3 jolt = new Vector3(0f, -0.025f, 0.01f) * Mathf.Exp(-crackAge * 14f) * snap;
            Set(Vector3.Lerp(fromPos, p, turn) + jolt, Quaternion.Slerp(fromRot, q, turn));
            float open = Smooth(Mathf.Clamp01((crackAge - 0.1f) / 0.3f));
            float close = Smooth(Mathf.Clamp01((crackAge - absorbTime + 0.25f) / 0.25f));
            arm.curl = Mathf.Lerp(Mathf.Lerp(Mathf.Lerp(fromCurl, 1f, snap), 0.12f, open), arm.restCurl, close);
            MoveCaps();
            if (crackAge >= absorbTime) Release();
        }
    }

    /// <summary>Pose locale (repère caméra) qui amène le centre de la prise sur un point, avec un roulis autour de l'avant-bras.</summary>
    void Pose(Vector3 grab, Vector3 forward, float roll, out Vector3 pos, out Quaternion rot)
    {
        rot = Quaternion.LookRotation(forward.normalized, Vector3.up) * Quaternion.Euler(0f, 0f, roll);
        pos = grab - rot * arm.palmOffset;
    }

    void Set(Vector3 pos, Quaternion rot)
    {
        arm.root.localPosition = pos;
        arm.root.localRotation = rot;
    }

    void ShowVial(bool on)
    {
        vial.gameObject.SetActive(on);
        if (!on) return;
        vial.localPosition = arm.palmOffset;
        vial.localRotation = Quaternion.identity;
        vial.localScale = Vector3.one * vialScale;
        glass.enabled = fluid.enabled = true;
        foreach (var c in new[] { capTop, capBottom })
        {
            c.localPosition = Vector3.zero; c.localRotation = Quaternion.identity; c.localScale = Vector3.one;
        }
    }

    void SetVial(float brightness, float crack)
    {
        fluid.GetPropertyBlock(mpb);
        mpb.SetFloat(idGlow, brightness);
        mpb.SetFloat(idBeat, Time.time * 1.6f);
        fluid.SetPropertyBlock(mpb);
        glass.GetPropertyBlock(mpb);
        mpb.SetFloat(idCrack, crack);
        glass.SetPropertyBlock(mpb);
    }

    void MoveCaps()
    {
        Vector3 g = arm.root.InverseTransformDirection(Vector3.down) * 5f;
        float a = crackAge;
        capTop.localPosition = new Vector3(0.25f, 0.75f, 0.1f) * a + g * (0.5f * a * a);
        capTop.localRotation = Quaternion.Euler(a * 700f, a * 200f, a * 500f);
        capBottom.localPosition = new Vector3(0.15f, -0.5f, -0.1f) * a + g * (0.5f * a * a);
        capBottom.localRotation = Quaternion.Euler(a * -600f, a * 150f, a * -450f);
        capTop.localScale = capBottom.localScale = Vector3.one * Mathf.Clamp01((0.8f - a) / 0.15f);
    }

    static float Smooth(float x) => x * x * (3f - 2f * x);
    static float EaseOut(float x) => 1f - (1f - x) * (1f - x) * (1f - x);

    // ------------------------------------------------------------------ lucioles de fluide et éclats de verre

    /// <summary>Nombre stable entre 0 et 1 propre à chaque luciole : même trajectoire à chaque image, sans rien mémoriser.</summary>
    static float H(int i, int k)
    {
        float x = Mathf.Sin(i * 12.9898f + k * 78.233f) * 43758.547f;
        return x - Mathf.Floor(x);
    }

    static float Depart(int i) => 0.16f + 0.4f * H(i, 1);
    static float Travel(int i) => 0.36f + 0.2f * H(i, 2);

    /// <summary>Position d'une luciole dans le repère du bras (coude à l'origine, main vers +Z, paume vers +X).</summary>
    Vector3 MotePos(int i, float a)
    {
        a = Mathf.Max(a, 0f);
        Vector3 g = arm.palmOffset;
        // 1. l'éclaboussure : jaillit de la paume puis flotte
        float th = H(i, 3) * Mathf.PI * 2f, cz = H(i, 4) * 2f - 1f, sz = Mathf.Sqrt(1f - cz * cz);
        Vector3 dir = new Vector3(Mathf.Abs(sz * Mathf.Cos(th)) * 0.9f + 0.25f, sz * Mathf.Sin(th), cz * 0.8f);
        Vector3 p = g + dir * (0.05f + 0.09f * H(i, 5)) * (1f - Mathf.Exp(-9f * a));
        float w = 5f + 4f * H(i, 6);
        p += new Vector3(Mathf.Sin(a * w + i), Mathf.Sin(a * w * 1.3f + i * 2.1f), Mathf.Cos(a * w * 0.9f + i * 1.7f)) * 0.012f * Mathf.Clamp01(a * 5f);
        // 2. l'aspiration : spirale autour de l'avant-bras, puis plonge dans le noyau par l'ouverture
        float s = Mathf.Clamp01((a - Depart(i)) / Travel(i));
        if (s <= 0f) return p;
        float end = Mathf.Lerp(-65f, 5f, H(i, 7)) * Mathf.Deg2Rad;
        float ang = end - (1f - s) * (2.5f + 2f * H(i, 8)) * (i % 2 == 0 ? 1f : -1f);
        float rad = Mathf.Lerp(Mathf.Lerp(0.115f, 0.066f, Mathf.Clamp01(s / 0.75f)), 0.012f, Smooth(Mathf.Clamp01((s - 0.75f) / 0.25f)));
        float z = Mathf.Lerp(g.z - 0.02f, Mathf.Lerp(0.09f, 0.21f, H(i, 9)), 1f - (1f - s) * (1f - s) * (1f - 0.4f * s));
        Vector3 spiral = new Vector3(0.006f + Mathf.Cos(ang) * rad, -0.004f + Mathf.Sin(ang) * rad, z);
        return Vector3.Lerp(p, spiral, Smooth(Mathf.Clamp01(s * 1.7f)));
    }

    void BuildFx()
    {
        var go = new GameObject("LuciolesFluide") { layer = arm.root.gameObject.layer };
        go.transform.SetParent(arm.root, false);
        int nv = (Motes + 1) * VertsPerMote + Shards * 3;   // + 1 : le halo de la fiole
        verts = new Vector3[nv]; cols = new Color[nv];
        var uv = new Vector2[nv];
        var tm = new int[(Motes + 1) * (6 + (Tail - 1) * 6)];
        var ts = new int[Shards * 3];
        int n = 0;
        for (int i = 0; i <= Motes; i++)
        {
            int b = i * VertsPerMote;
            uv[b] = new Vector2(0f, 0f); uv[b + 1] = new Vector2(1f, 0f); uv[b + 2] = new Vector2(1f, 1f); uv[b + 3] = new Vector2(0f, 1f);
            tm[n++] = b; tm[n++] = b + 1; tm[n++] = b + 2; tm[n++] = b; tm[n++] = b + 2; tm[n++] = b + 3;
            for (int k = 0; k < Tail; k++)
            {
                float v = 0.5f + 0.5f * k / (Tail - 1f);   // du centre lumineux du halo vers son bord
                int c = b + 4 + k * 2;
                uv[c] = new Vector2(0f, v); uv[c + 1] = new Vector2(1f, v);
                if (k == Tail - 1) continue;
                tm[n++] = c; tm[n++] = c + 1; tm[n++] = c + 3; tm[n++] = c; tm[n++] = c + 3; tm[n++] = c + 2;
            }
        }
        for (int i = 0; i < ts.Length; i++) ts[i] = (Motes + 1) * VertsPerMote + i;
        mesh = new Mesh { name = "LuciolesFluide" };
        mesh.MarkDynamic();
        mesh.vertices = verts; mesh.uv = uv; mesh.colors = cols;
        mesh.subMeshCount = 2;
        mesh.SetTriangles(tm, 0); mesh.SetTriangles(ts, 1);
        mesh.bounds = new Bounds(new Vector3(0f, 0f, 0.25f), Vector3.one * 3f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        fx = go.AddComponent<MeshRenderer>();
        fx.sharedMaterials = new[] { moteMat, shardMat };
        fx.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fx.receiveShadows = false;
        fx.enabled = false;

        var lg = new GameObject("LumiereFiole");
        lg.transform.SetParent(arm.root, false);
        glow = lg.AddComponent<Light>();
        glow.type = LightType.Point; glow.color = new Color(0.35f, 0.65f, 1f); glow.range = 2.5f; glow.intensity = 0f;
        glow.shadows = LightShadows.None;
        glow.enabled = false;
    }

    void OnDestroy() { if (mesh) Destroy(mesh); }

    void LateUpdate()
    {
        bool holding = state == S.Raise && vial.gameObject.activeSelf;
        bool flowing = crackAge < 1.3f && arm.Visible;
        fx.enabled = glow.enabled = holding || flowing;
        if (!fx.enabled) return;

        Vector3 eye = arm.root.InverseTransformPoint(cam.transform.position);
        for (int i = 0; i < Motes; i++) Mote(i, flowing ? crackAge : -1f, eye);
        // halo de la fiole tenue, puis éclair du craquage
        float h = holding ? 0.28f + 0.08f * Mathf.Sin(t * 22f) + 0.5f * Mathf.Clamp01((t - squeezeTime) / (crackTime - squeezeTime)) : flowing ? 1.3f * Mathf.Exp(-crackAge * 11f) : 0f;
        Quad(Motes * VertsPerMote, arm.palmOffset, eye, holding ? 0.085f : 0.12f + crackAge * 0.5f, new Color(0.6f, 0.85f, 1f, Mathf.Clamp01(h)));
        for (int k = 0; k < Tail * 2; k++) verts[Motes * VertsPerMote + 4 + k] = arm.palmOffset;
        ShardsAt(flowing ? crackAge : 99f);
        mesh.vertices = verts;
        mesh.colors = cols;

        glow.transform.localPosition = Vector3.Lerp(arm.palmOffset + new Vector3(0.05f, 0f, 0f), new Vector3(0.09f, 0.02f, 0.16f), flowing && !holding ? Mathf.Clamp01(crackAge / 0.7f) : 0f);
        glow.intensity = holding ? 0.5f + h : 2.4f * Mathf.Exp(-crackAge * 6f) + 0.9f * Mathf.Clamp01((1.3f - crackAge) / 0.4f);

        if (!flowing) return;
        // chaque arrivée ravive les veines du bras
        int n = 0;
        for (int i = 0; i < Motes; i++) if (crackAge >= Depart(i) + Travel(i)) n++;
        if (n > arrived && arm.pulse) arm.pulse.Surge(1f + 1.5f * n / Motes);
        arrived = n;
    }

    void Mote(int i, float a, Vector3 eye)
    {
        int b = i * VertsPerMote;
        float end = Depart(i) + Travel(i);
        float alpha = a < 0f ? 0f : Mathf.Clamp01(a / 0.03f) * Mathf.Clamp01((end + 0.06f - a) / 0.06f);
        if (alpha <= 0f)
        {
            for (int k = 0; k < VertsPerMote; k++) { verts[b + k] = arm.palmOffset; cols[b + k] = Color.clear; }
            return;
        }
        float tw = 0.75f + 0.25f * Mathf.Sin(a * (18f + 10f * H(i, 10)) + i * 1.3f);   // scintillement de luciole
        float size = Mathf.Lerp(0.007f, 0.014f, H(i, 11) * H(i, 11));
        Vector3 p = MotePos(i, a);
        Quad(b, p, eye, size, new Color(0.75f, 0.92f, 1f, alpha * tw));
        // traînée : les positions passées de la même trajectoire
        Vector3 prev = p;
        for (int k = 0; k < Tail; k++)
        {
            Vector3 q = MotePos(i, a - k * 0.016f);
            Vector3 along = k == 0 ? p - MotePos(i, a - 0.016f) : prev - q;
            Vector3 side = Vector3.Cross(along, eye - q);
            side = side.sqrMagnitude > 1e-14f ? side.normalized : Vector3.zero;
            float w = size * 0.55f * (1f - k / (float)Tail);
            verts[b + 4 + k * 2] = q - side * w;
            verts[b + 5 + k * 2] = q + side * w;
            cols[b + 4 + k * 2] = cols[b + 5 + k * 2] = new Color(0.45f, 0.75f, 1f, alpha * 0.8f);
            prev = q;
        }
    }

    void Quad(int b, Vector3 p, Vector3 eye, float r, Color c)
    {
        Vector3 f = (eye - p).normalized;
        Vector3 x = Vector3.Cross(Mathf.Abs(f.y) < 0.95f ? Vector3.up : Vector3.right, f).normalized * r;
        Vector3 y = Vector3.Cross(f, x);
        verts[b] = p - x - y; verts[b + 1] = p + x - y; verts[b + 2] = p + x + y; verts[b + 3] = p - x + y;
        cols[b] = cols[b + 1] = cols[b + 2] = cols[b + 3] = c;
    }

    void ShardsAt(float a)
    {
        int b = (Motes + 1) * VertsPerMote;
        Vector3 g = arm.root.InverseTransformDirection(Vector3.down) * 4f;
        float fade = Mathf.Clamp01((0.65f - a) / 0.3f);
        for (int i = 0; i < Shards; i++)
        {
            int v = b + i * 3, s = i + 100;
            if (fade <= 0f) { verts[v] = verts[v + 1] = verts[v + 2] = arm.palmOffset; continue; }
            float th = H(s, 0) * Mathf.PI * 2f, cy = H(s, 1) * 2f - 1f, sy = Mathf.Sqrt(1f - cy * cy);
            Vector3 d = new Vector3(Mathf.Abs(Mathf.Cos(th)) * sy + 0.2f, cy, Mathf.Sin(th) * sy);
            Vector3 p = arm.palmOffset + new Vector3(0f, (H(s, 2) - 0.5f) * 0.06f, 0f) + d * (0.25f + 0.6f * H(s, 3)) * a + g * (0.5f * a * a);
            Quaternion q = Quaternion.Euler(a * 900f * (H(s, 4) - 0.3f) + i * 40f, a * 700f * H(s, 5), i * 77f);
            float r = Mathf.Lerp(0.0025f, 0.007f, H(s, 6));
            verts[v] = p + q * new Vector3(-r, -r * 0.7f, 0f); verts[v + 1] = p + q * new Vector3(r, -r * 0.4f, 0f); verts[v + 2] = p + q * new Vector3(r * 0.2f, r * 1.3f, 0f);
            float glint = 0.25f + 0.55f * Mathf.Abs(Mathf.Sin(a * 30f * (0.5f + H(s, 7)) + i));
            cols[v] = cols[v + 1] = cols[v + 2] = new Color(0.8f, 0.9f, 0.7f, fade * glint);
        }
    }
}
