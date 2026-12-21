using UnityEngine;

/// <summary>Vague d'énergie bleue lancée par l'épée en phase 3 (rasante : on la saute ou on l'esquive), et anneaux d'onde au sol.</summary>
public class KnightWave : MonoBehaviour
{
    static Mesh crescent, ring;
    KnightBoss boss;
    Material mat;
    Vector3 origin, dir;
    float speed, dur, t, size = 1f;
    bool hit;

    public static KnightWave Create(Material m)
    {
        var go = new GameObject("VagueBleue");
        go.AddComponent<MeshFilter>().sharedMesh = Crescent();
        var r = go.AddComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        var w = go.AddComponent<KnightWave>();
        w.mat = new Material(m);
        r.sharedMaterial = w.mat;
        go.SetActive(false);
        return w;
    }

    public void Launch(KnightBoss b, Vector3 from, Vector3 direction, float spd, float duration, float scale = 1f)
    {
        size = scale;
        boss = b; origin = from; origin.y = 0f; dir = direction; dir.y = 0f; dir.Normalize();
        speed = spd; dur = duration; t = 0f; hit = false;
        gameObject.SetActive(true);
        Update();
    }

    void Update()
    {
        t += Time.deltaTime;
        float along = speed * t;
        transform.position = origin + dir * along;
        transform.rotation = Quaternion.LookRotation(dir);
        float grow = 1f + t * 0.6f;
        transform.localScale = new Vector3(grow * size, Mathf.Min(size, 1.2f), size);
        float a = Mathf.Clamp01(t / 0.08f) * (1f - Mathf.SmoothStep(0f, 1f, (t - dur * 0.6f) / (dur * 0.4f)));
        mat.SetColor("_TintColor", new Color(0.35f, 0.75f, 2.6f, a));

        var gm = GameManager.I;
        if (!hit && gm)
        {
            Vector3 rel = gm.player.transform.position - transform.position;
            float ahead = Vector3.Dot(rel, dir), side = Vector3.Dot(rel, transform.right);
            if (Mathf.Abs(ahead) < 0.8f * size && Mathf.Abs(side) < 1.7f * grow * size && gm.player.transform.position.y < 0.9f)
            {
                hit = true;
                boss.WaveHit(dir);
            }
        }
        if (gm && Random.value < 0.5f) gm.fx.Dust(transform.position + transform.right * Random.Range(-1.4f, 1.4f) * grow * size, 1, 0.3f * size, 0.5f);
        if (t >= dur) gameObject.SetActive(false);
    }

    /// <summary>Anneau d'énergie qui s'étend au sol puis s'efface.</summary>
    public static void Ring(Material m, Vector3 center, float radius, float duration)
    {
        var go = new GameObject("AnneauBleu");
        go.transform.position = center + Vector3.up * 0.06f;
        go.AddComponent<MeshFilter>().sharedMesh = RingMesh();
        var r = go.AddComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = new Material(m);
        var fx = go.AddComponent<RingFx>();
        fx.radius = radius; fx.duration = duration;
    }

    class RingFx : MonoBehaviour
    {
        public float radius, duration;
        float t;
        Material mat;
        void Start() { mat = GetComponent<MeshRenderer>().sharedMaterial; }
        void Update()
        {
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / duration);
            float s = Mathf.Lerp(0.2f, 1f, 1f - (1f - k) * (1f - k)) * radius;
            transform.localScale = new Vector3(s, 1f, s);
            mat.SetColor("_TintColor", new Color(0.35f, 0.7f, 2.4f, (1f - k) * (1f - k)));
            if (t >= duration) { Destroy(mat); Destroy(gameObject); }
        }
    }

    static Mesh Crescent()
    {
        if (crescent) return crescent;
        // ruban vertical courbé (arc de 110°, rayon 1,7 m, 1,1 m de haut), dégradé vers le haut
        int n = 24;
        var v = new Vector3[(n + 1) * 2];
        var c = new Color[v.Length];
        var uv = new Vector2[v.Length];
        var tri = new int[n * 6];
        for (int i = 0; i <= n; i++)
        {
            float a = Mathf.Lerp(-55f, 55f, i / (float)n) * Mathf.Deg2Rad;
            Vector3 p = new Vector3(Mathf.Sin(a) * 1.7f, 0f, Mathf.Cos(a) * 1.7f - 1.7f);
            float edge = Mathf.Sin(i / (float)n * Mathf.PI);
            v[i * 2] = p; v[i * 2 + 1] = p + Vector3.up * (0.4f + 0.7f * edge);
            c[i * 2] = new Color(1f, 1f, 1f, edge); c[i * 2 + 1] = new Color(1f, 1f, 1f, 0f);
            uv[i * 2] = new Vector2(i / (float)n, 0f); uv[i * 2 + 1] = new Vector2(i / (float)n, 1f);
        }
        for (int i = 0; i < n; i++)
        {
            int k = i * 6, a = i * 2;
            tri[k] = a; tri[k + 1] = a + 1; tri[k + 2] = a + 2;
            tri[k + 3] = a + 2; tri[k + 4] = a + 1; tri[k + 5] = a + 3;
        }
        crescent = new Mesh { name = "Croissant", vertices = v, colors = c, uv = uv, triangles = tri };
        crescent.RecalculateBounds();
        return crescent;
    }

    public static Mesh RingMesh()
    {
        if (ring) return ring;
        int n = 48;
        var v = new Vector3[(n + 1) * 3];
        var c = new Color[v.Length];
        var uv = new Vector2[v.Length];
        var tri = new int[n * 12];
        for (int i = 0; i <= n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            v[i * 3] = d * 0.78f; v[i * 3 + 1] = d * 0.93f; v[i * 3 + 2] = d * 1.0f;
            c[i * 3] = new Color(1f, 1f, 1f, 0f); c[i * 3 + 1] = Color.white; c[i * 3 + 2] = new Color(1f, 1f, 1f, 0f);
            uv[i * 3] = uv[i * 3 + 1] = uv[i * 3 + 2] = new Vector2(0.5f, 0.5f);
        }
        for (int i = 0; i < n; i++)
        {
            int k = i * 12, a = i * 3, b = (i + 1) * 3;
            tri[k] = a; tri[k + 1] = a + 1; tri[k + 2] = b;
            tri[k + 3] = b; tri[k + 4] = a + 1; tri[k + 5] = b + 1;
            tri[k + 6] = a + 1; tri[k + 7] = a + 2; tri[k + 8] = b + 1;
            tri[k + 9] = b + 1; tri[k + 10] = a + 2; tri[k + 11] = b + 2;
        }
        ring = new Mesh { name = "Anneau", vertices = v, colors = c, uv = uv, triangles = tri };
        ring.RecalculateBounds();
        return ring;
    }
}
