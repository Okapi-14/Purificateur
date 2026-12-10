using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cheap pooled effects made of small cubes: sparks, debris, shockwave rings, glints, light flashes.
/// No particle asset needed. Effects run on scaled time, so hitstop freezes them too.
/// </summary>
public class FXManager : MonoBehaviour
{
    public Material sparkMat, emberMat, debrisMat, dustMat, glintMat, glintRedMat, coreMat;

    class P
    {
        public Transform t;
        public MeshRenderer r;
        public Vector3 vel, baseScale;
        public float life, maxLife, gravity, drag, spin;
        public bool bounce, billboard, stretch, active;
        public Transform follow;
        public Vector3 followOffset;
    }

    readonly List<P> pool = new List<P>();
    readonly List<Light> lights = new List<Light>();
    readonly List<float> lightEnd = new List<float>();
    readonly List<float> lightStart = new List<float>();
    readonly List<float> lightPeak = new List<float>();
    Mesh cube;
    int next;
    Camera cam;

    void Awake()
    {
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube = tmp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tmp);
        for (int i = 0; i < 500; i++)
        {
            var go = new GameObject("fx");
            go.transform.SetParent(transform);
            go.AddComponent<MeshFilter>().sharedMesh = cube;
            var r = go.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.SetActive(false);
            pool.Add(new P { t = go.transform, r = r });
        }
        for (int i = 0; i < 6; i++)
        {
            var go = new GameObject("fxLight");
            go.transform.SetParent(transform);
            var l = go.AddComponent<Light>();
            l.type = LightType.Point;
            l.shadows = LightShadows.None;
            l.enabled = false;
            lights.Add(l);
            lightEnd.Add(0f); lightStart.Add(0f); lightPeak.Add(0f);
        }
    }

    P Spawn(Material m, Vector3 pos, Vector3 vel, Vector3 scale, float life)
    {
        P p = null;
        for (int k = 0; k < pool.Count; k++)
        {
            var c = pool[(next + k) % pool.Count];
            if (!c.active) { p = c; next = (next + k + 1) % pool.Count; break; }
        }
        if (p == null) { p = pool[next]; next = (next + 1) % pool.Count; }
        p.active = true;
        p.t.gameObject.SetActive(true);
        p.r.sharedMaterial = m;
        p.t.position = pos;
        p.t.rotation = Random.rotation;
        p.t.localScale = scale;
        p.baseScale = scale;
        p.vel = vel;
        p.life = 0f;
        p.maxLife = life;
        p.gravity = 0f;
        p.drag = 0f;
        p.spin = 0f;
        p.bounce = p.billboard = p.stretch = false;
        p.follow = null;
        return p;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        if (!cam) cam = Camera.main;
        for (int i = 0; i < pool.Count; i++)
        {
            var p = pool[i];
            if (!p.active) continue;
            p.life += dt;
            if (p.life >= p.maxLife) { p.active = false; p.t.gameObject.SetActive(false); continue; }
            float k = p.life / p.maxLife;
            if (p.follow) p.t.position = p.follow.position + p.followOffset;
            else
            {
                p.vel += Vector3.down * p.gravity * dt;
                p.vel *= Mathf.Max(0f, 1f - p.drag * dt);
                Vector3 pos = p.t.position + p.vel * dt;
                if (p.bounce && pos.y < 0.1f && p.vel.y < 0f)
                {
                    pos.y = 0.1f;
                    p.vel.y = -p.vel.y * 0.3f;
                    p.vel.x *= 0.6f; p.vel.z *= 0.6f;
                }
                p.t.position = pos;
            }
            if (p.billboard && cam)
            {
                p.t.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, 45f + p.spin * p.life);
                float s = Mathf.Sin(k * Mathf.PI);
                p.t.localScale = new Vector3(p.baseScale.x * s, p.baseScale.y * s, 0.01f);
            }
            else if (p.stretch && p.vel.sqrMagnitude > 0.01f)
            {
                p.t.rotation = Quaternion.LookRotation(p.vel);
                float len = Mathf.Clamp(p.vel.magnitude * 0.012f, p.baseScale.x, 0.6f);
                p.t.localScale = new Vector3(p.baseScale.x, p.baseScale.y, len) * (1f - k);
            }
            else
            {
                p.t.localScale = p.baseScale * (1f - k * k);
            }
        }

        for (int i = 0; i < lights.Count; i++)
        {
            var l = lights[i];
            if (!l.enabled) continue;
            float now = Time.time;
            if (now >= lightEnd[i]) { l.enabled = false; continue; }
            float k = (now - lightStart[i]) / Mathf.Max(0.001f, lightEnd[i] - lightStart[i]);
            l.intensity = lightPeak[i] * (1f - k);
        }
    }

    // ------------------------------------------------------------------ public effects

    public void Sparks(Vector3 pos, Vector3 dir, int count, float speed, bool orange = false, float size = 0.05f)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 v = (dir.normalized + Random.insideUnitSphere * 0.9f).normalized * speed * Random.Range(0.4f, 1.2f);
            var p = Spawn(orange ? emberMat : sparkMat, pos, v, Vector3.one * size * Random.Range(0.6f, 1.3f), Random.Range(0.25f, 0.6f));
            p.gravity = 14f;
            p.drag = 2.5f;
            p.stretch = true;
        }
    }

    public void Debris(Vector3 pos, int count, float speed, float size, Material m = null)
    {
        for (int i = 0; i < count; i++)
        {
            Vector3 v = (Vector3.up * 0.8f + Random.insideUnitSphere).normalized * speed * Random.Range(0.4f, 1.1f);
            var p = Spawn(m ? m : debrisMat, pos + Random.insideUnitSphere * 0.5f, v, Vector3.one * size * Random.Range(0.5f, 1.4f), Random.Range(1.0f, 2.2f));
            p.gravity = 20f;
            p.bounce = true;
        }
    }

    public void Dust(Vector3 pos, int count, float radius, float size = 0.6f)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 c = Random.insideUnitCircle * radius;
            Vector3 v = new Vector3(c.x, 0f, c.y).normalized * Random.Range(2f, 6f) + Vector3.up * Random.Range(0.5f, 2.5f);
            var p = Spawn(dustMat, pos + new Vector3(c.x, 0.2f, c.y), v, Vector3.one * size * Random.Range(0.6f, 1.5f), Random.Range(0.8f, 1.6f));
            p.drag = 2f;
        }
    }

    public void Shockwave(Vector3 center, float radius, float duration, bool red = false)
    {
        int n = 40;
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * Mathf.PI * 2f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var p = Spawn(red ? glintRedMat : emberMat, center + d * 0.5f + Vector3.up * 0.25f, d * (radius / duration), new Vector3(0.5f, 0.12f, 0.9f), duration);
            p.t.rotation = Quaternion.LookRotation(d);
        }
        Dust(center, 18, radius * 0.4f, 0.9f);
    }

    /// <summary>The star-shaped flash on the boss weapon, 0.3 s before an impact.</summary>
    public void Glint(Transform follow, Vector3 offset, bool perilous)
    {
        for (int i = 0; i < 2; i++)
        {
            var p = Spawn(perilous ? glintRedMat : glintMat, follow.position + offset, Vector3.zero, i == 0 ? new Vector3(2.6f, 0.18f, 0.01f) : new Vector3(0.18f, 2.6f, 0.01f), 0.32f);
            p.follow = follow;
            p.followOffset = offset;
            p.billboard = true;
            p.spin = 120f;
        }
    }

    public void CoreShatter(Vector3 pos)
    {
        Sparks(pos, Vector3.up, 60, 22f, true, 0.09f);
        Debris(pos, 26, 14f, 0.35f, coreMat);
        Flash(pos, new Color(1f, 0.55f, 0.2f), 9f, 25f, 0.6f);
    }

    public void Flash(Vector3 pos, Color c, float intensity, float range, float duration)
    {
        for (int i = 0; i < lights.Count; i++)
        {
            if (lights[i].enabled && i < lights.Count - 1) continue;
            var l = lights[i];
            l.transform.position = pos;
            l.color = c;
            l.range = range;
            l.intensity = intensity;
            l.enabled = true;
            lightStart[i] = Time.time;
            lightEnd[i] = Time.time + duration;
            lightPeak[i] = intensity;
            return;
        }
    }
}
