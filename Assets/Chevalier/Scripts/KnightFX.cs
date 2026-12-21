using UnityEngine;

/// <summary>
/// Effets des attaques à distance du Chevalier géant : orbes d'énergie (parables), rayon de la visière,
/// cercle d'impact au sol pendant les grands bonds.
/// </summary>
public static class KnightFX
{
    const int EnvMask = ~((1 << 2) | (1 << 8) | (1 << 9));
    static Texture2D beamTex;
    static Mesh quad;

    /// <summary>Dégradé doux en travers (v) : cœur blanc, bords transparents.</summary>
    static Texture2D BeamTex()
    {
        if (beamTex) return beamTex;
        beamTex = new Texture2D(4, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Faisceau" };
        for (int y = 0; y < 64; y++)
        {
            float v = (y + 0.5f) / 64f * 2f - 1f;
            float a = Mathf.Exp(-v * v * 5f) * 0.7f + Mathf.Exp(-v * v * 60f) * 0.6f;
            for (int x = 0; x < 4; x++) beamTex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(a)));
        }
        beamTex.Apply();
        return beamTex;
    }

    static Mesh Quad()
    {
        if (quad) return quad;
        quad = new Mesh { name = "Billboard" };
        quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
        quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
        quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
        quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        quad.RecalculateBounds();
        return quad;
    }

    /// <summary>Halo toujours tourné vers la caméra.</summary>
    class Billboard : MonoBehaviour
    {
        void LateUpdate()
        {
            var c = Camera.main;
            if (c) transform.rotation = Quaternion.LookRotation(transform.position - c.transform.position, c.transform.up);
        }
    }

    static MeshRenderer Halo(Transform parent, Material m, Color tint, float size)
    {
        var g = new GameObject("Halo");
        g.transform.SetParent(parent, false);
        g.transform.localScale = Vector3.one * size;
        g.AddComponent<MeshFilter>().sharedMesh = Quad();
        var r = g.AddComponent<MeshRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sharedMaterial = new Material(m);
        r.sharedMaterial.SetColor("_TintColor", tint);
        g.AddComponent<Billboard>();
        return r;
    }

    // ================================================================== orbe

    public class Orb : MonoBehaviour
    {
        enum S { Off, Held, Fly, Back }
        S s = S.Off;
        KnightBoss boss;
        int index, count;
        Vector3 vel;
        float speed, turn, t;
        MeshRenderer core, glow;
        Light lt;
        TrailRenderer trail;

        public bool Held => s == S.Held;

        public static Orb Create(Material halo, Material fx)
        {
            var go = new GameObject("OrbeBleue");
            var o = go.AddComponent<Orb>();
            o.glow = Halo(go.transform, halo, new Color(0.35f, 0.7f, 2.4f, 0.9f), 2.0f);
            o.core = Halo(go.transform, halo, new Color(1.6f, 2.2f, 3.2f, 1f), 0.7f);
            o.lt = go.AddComponent<Light>();
            o.lt.type = LightType.Point; o.lt.color = new Color(0.35f, 0.65f, 1f); o.lt.range = 7f; o.lt.intensity = 2.2f; o.lt.shadows = LightShadows.None;
            o.trail = go.AddComponent<TrailRenderer>();
            o.trail.time = 0.35f; o.trail.minVertexDistance = 0.2f;
            o.trail.widthCurve = new AnimationCurve(new Keyframe(0f, 0.9f), new Keyframe(1f, 0f));
            var tm = new Material(fx); tm.SetColor("_TintColor", new Color(0.35f, 0.7f, 2.4f, 0.6f));
            tm.mainTexture = BeamTex();
            o.trail.sharedMaterial = tm;
            o.trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.SetActive(false);
            return o;
        }

        public void Hold(KnightBoss b, int i, int n)
        {
            boss = b; index = i; count = n; t = 0f;
            s = S.Held;
            transform.position = b.OrbHoldPoint(i, n);
            transform.localScale = Vector3.one * 0.2f;
            gameObject.SetActive(true);
            trail.Clear();
            trail.emitting = false;
        }

        public void Launch(Vector3 aim, float spd, float turnRate)
        {
            if (s != S.Held) return;
            s = S.Fly; t = 0f; speed = spd; turn = turnRate;
            vel = (aim - transform.position).normalized * speed;
            trail.emitting = true;
        }

        public void Fizzle()
        {
            if (!gameObject.activeSelf) return;
            var gm = GameManager.I;
            if (gm) gm.fx.Flash(transform.position, new Color(0.4f, 0.7f, 1f), 3f, 6f, 0.2f);
            s = S.Off;
            gameObject.SetActive(false);
        }

        void Explode()
        {
            var gm = GameManager.I;
            if (gm)
            {
                gm.fx.Flash(transform.position, new Color(0.4f, 0.7f, 1f), 6f, 10f, 0.3f);
                gm.fx.Sparks(transform.position, Vector3.up, 14, 7f, false, 0.05f);
            }
            if (boss) PetalBurst.Spawn(transform.position, boss.petalMat, boss.flakeMat, null, 0.06f);
            SoundBank.PlayAt("impact", transform.position, 0.7f, 1.6f, 0.6f);
            s = S.Off;
            gameObject.SetActive(false);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || s == S.Off) return;
            t += dt;
            var gm = GameManager.I;
            float pulse = 1f + 0.15f * Mathf.Sin(Time.time * 30f + index);
            if (s == S.Held)
            {
                transform.position = Vector3.Lerp(transform.position, boss.OrbHoldPoint(index, count), 1f - Mathf.Exp(-10f * dt));
                transform.localScale = Vector3.one * Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(t / 0.35f)) * pulse;
                return;
            }
            transform.localScale = Vector3.one * pulse;
            Vector3 p = transform.position;
            if (s == S.Fly)
            {
                // tête chercheuse au début seulement : on l'évite en changeant de direction au dernier moment
                if (t < 1.1f && gm)
                {
                    Vector3 want = (gm.player.cameraHolder.position - Vector3.up * 0.4f - p).normalized * speed;
                    vel = Vector3.RotateTowards(vel, want, turn * Mathf.Deg2Rad * dt, 0f);
                }
                Vector3 step = vel * dt;
                if (Physics.Raycast(p, step.normalized, out RaycastHit h, step.magnitude + 0.3f, EnvMask, QueryTriggerInteraction.Ignore))
                { transform.position = h.point; Explode(); return; }
                transform.position = p + step;
                if (gm && HitsPlayer(gm))
                {
                    var outcome = boss.OrbHit(transform.position, vel.normalized);
                    if (outcome == HitOutcome.Parried)
                    {
                        // renvoyée au chevalier
                        s = S.Back; t = 0f;
                        vel = (boss.heartBone.position - transform.position).normalized * speed * 1.6f;
                        SoundBank.Play2D("parry", 0.8f, 1.4f);
                    }
                    else if (outcome != HitOutcome.Dodged) { Explode(); return; }
                }
                if (t > 5f) Fizzle();
            }
            else if (s == S.Back)
            {
                Vector3 target = boss.heartBone.position;
                vel = Vector3.RotateTowards(vel, (target - p).normalized * vel.magnitude, 6f * dt, 0f);
                transform.position = p + vel * dt;
                if ((transform.position - target).magnitude < 0.35f * boss.K || t > 3f)
                {
                    boss.OnOrbReflected(8f);
                    Explode();
                }
            }
        }

        bool HitsPlayer(GameManager gm)
        {
            Vector3 a = gm.player.transform.position + Vector3.up * 0.4f;
            Vector3 b = gm.player.transform.position + Vector3.up * (gm.player.Height - 0.3f);
            Vector3 p = transform.position;
            Vector3 ab = b - a;
            float k = Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude);
            return (a + ab * k - p).magnitude < 0.85f;
        }
    }

    // ================================================================== rayon

    public class Beam : MonoBehaviour
    {
        LineRenderer core, outer, aimLine;
        MeshRenderer eyeGlow, endGlow;
        Light endLight;
        float charge;

        public static Beam Create(Material fx, Material halo)
        {
            var go = new GameObject("RayonVisiere");
            var b = go.AddComponent<Beam>();
            b.core = Line(go.transform, fx, new Color(1.6f, 2.2f, 3.4f, 1f), 0.5f);
            b.outer = Line(go.transform, fx, new Color(0.3f, 0.6f, 2.4f, 0.55f), 2.4f);
            b.aimLine = Line(go.transform, fx, new Color(0.5f, 0.8f, 2.6f, 0.5f), 0.08f);
            b.eyeGlow = Halo(go.transform, halo, new Color(0.6f, 1.0f, 3.0f, 1f), 1f);
            b.endGlow = Halo(go.transform, halo, new Color(0.6f, 1.0f, 3.0f, 1f), 3.5f);
            b.endLight = new GameObject("LumiereImpact").AddComponent<Light>();
            b.endLight.transform.SetParent(go.transform, false);
            b.endLight.type = LightType.Point; b.endLight.color = new Color(0.4f, 0.7f, 1f); b.endLight.range = 9f; b.endLight.intensity = 3f; b.endLight.shadows = LightShadows.None;
            b.Stop();
            return b;
        }

        static LineRenderer Line(Transform parent, Material fx, Color tint, float width)
        {
            var g = new GameObject("Faisceau");
            g.transform.SetParent(parent, false);
            var l = g.AddComponent<LineRenderer>();
            var m = new Material(fx);
            m.mainTexture = BeamTex();
            m.SetColor("_TintColor", tint);
            l.sharedMaterial = m;
            l.positionCount = 2;
            l.useWorldSpace = true;
            l.widthMultiplier = width;
            l.textureMode = LineTextureMode.Stretch;
            l.alignment = LineAlignment.View;
            l.numCapVertices = 4;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            return l;
        }

        public void Charge(Vector3 eye)
        {
            charge = 0f;
            eyeGlow.gameObject.SetActive(true);
            eyeGlow.transform.position = eye;
            eyeGlow.transform.localScale = Vector3.one * 0.1f;
        }

        public void Aim(Vector3 eye, Vector3 at, float k)
        {
            charge = k;
            eyeGlow.gameObject.SetActive(true);
            eyeGlow.transform.position = eye;
            eyeGlow.transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 3.2f, k) * (1f + 0.1f * Mathf.Sin(Time.time * 40f));
            aimLine.enabled = k > 0.25f;
            aimLine.SetPosition(0, eye);
            aimLine.SetPosition(1, eye + (at - eye) * 1.3f);
            aimLine.widthMultiplier = Mathf.Lerp(0.03f, 0.12f, k);
        }

        public void Fire(Vector3 eye, Vector3 end, float alpha)
        {
            aimLine.enabled = false;
            core.enabled = outer.enabled = true;
            float w = 1f + 0.12f * Mathf.Sin(Time.time * 55f);
            core.SetPosition(0, eye); core.SetPosition(1, end); core.widthMultiplier = 0.55f * w * alpha;
            outer.SetPosition(0, eye); outer.SetPosition(1, end); outer.widthMultiplier = 2.6f * w * alpha;
            eyeGlow.gameObject.SetActive(true);
            eyeGlow.transform.position = eye;
            eyeGlow.transform.localScale = Vector3.one * 3.6f * w;
            endGlow.gameObject.SetActive(true);
            endGlow.transform.position = end + (eye - end).normalized * 0.3f;
            endGlow.transform.localScale = Vector3.one * 4.5f * w * alpha;
            endLight.enabled = true;
            endLight.transform.position = end + Vector3.up * 0.6f;
        }

        public void Stop()
        {
            core.enabled = outer.enabled = aimLine.enabled = false;
            eyeGlow.gameObject.SetActive(false);
            endGlow.gameObject.SetActive(false);
            endLight.enabled = false;
        }
    }

    // ================================================================== cercle d'impact

    public class Marker : MonoBehaviour
    {
        MeshRenderer outerR, innerR;
        float t, dur, radius;
        bool on;

        public static Marker Create(Material fx)
        {
            var go = new GameObject("CercleImpact");
            var m = go.AddComponent<Marker>();
            m.outerR = Ring(go.transform, fx);
            m.innerR = Ring(go.transform, fx);
            go.SetActive(false);
            return m;
        }

        static MeshRenderer Ring(Transform parent, Material fx)
        {
            var g = new GameObject("Anneau");
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = KnightWave.RingMesh();
            var r = g.AddComponent<MeshRenderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.sharedMaterial = new Material(fx);
            return r;
        }

        public void Show(Vector3 center, float r, float duration)
        {
            transform.position = new Vector3(center.x, 0.08f, center.z);
            radius = r; dur = Mathf.Max(0.1f, duration); t = 0f; on = true;
            gameObject.SetActive(true);
            Update();
        }

        public void Hide() { on = false; gameObject.SetActive(false); }

        void Update()
        {
            if (!on) return;
            t += Time.deltaTime;
            float k = Mathf.Clamp01(t / dur);
            float blink = 0.75f + 0.25f * Mathf.Sin(Time.time * Mathf.Lerp(8f, 30f, k));
            outerR.transform.localScale = new Vector3(radius, 1f, radius);
            outerR.sharedMaterial.SetColor("_TintColor", new Color(2.6f, 0.45f, 0.25f, 0.85f * blink));
            float s = Mathf.Lerp(0.05f, 1f, k) * radius;
            innerR.transform.localScale = new Vector3(s, 1f, s);
            innerR.sharedMaterial.SetColor("_TintColor", new Color(2.2f, 0.4f, 0.2f, 0.5f));
            if (t > dur + 0.3f) Hide();
        }
    }
}
