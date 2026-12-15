using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every sound of the prototype is synthesized at startup: no audio asset is needed.
/// Replace these with real sounds later by loading clips with the same names.
/// </summary>
public static class SoundBank
{
    const int SR = 44100;
    static Dictionary<string, AudioClip> clips;
    static System.Random rng = new System.Random(1234);

    static GameObject host;
    static AudioSource[] pool2D, pool3D;
    static int i2, i3;

    public static void Init()
    {
        if (clips == null) Generate();
        if (host) return;
        host = new GameObject("SoundBank");
        pool2D = new AudioSource[16];
        pool3D = new AudioSource[20];
        for (int i = 0; i < pool2D.Length; i++)
        {
            var s = host.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            pool2D[i] = s;
        }
        for (int i = 0; i < pool3D.Length; i++)
        {
            var go = new GameObject("src3D");
            go.transform.SetParent(host.transform);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0.85f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = 8f;
            s.maxDistance = 120f;
            s.dopplerLevel = 0f;
            pool3D[i] = s;
        }
    }

    public static AudioClip Get(string name)
    {
        var o = SoundOverrides.Pick(name); if (o) return o;
        if (clips == null) Generate();
        clips.TryGetValue(name, out var c);
        return c;
    }

    public static void Play2D(string name, float volume = 1f, float pitch = 1f)
    {
        var c = Get(name);
        if (!c || pool2D == null) return;
        var s = pool2D[i2 = (i2 + 1) % pool2D.Length];
        s.pitch = pitch;
        s.PlayOneShot(c, volume);
    }

    public static void PlayAt(string name, Vector3 pos, float volume = 1f, float pitch = 1f, float spatial = 0.85f)
    {
        var c = Get(name);
        if (!c || pool3D == null) return;
        var s = pool3D[i3 = (i3 + 1) % pool3D.Length];
        s.transform.position = pos;
        s.pitch = pitch;
        s.spatialBlend = spatial;
        s.Stop();
        s.clip = c;
        s.volume = volume;
        s.Play();
    }

    // ------------------------------------------------------------------ synthesis

    static float Rnd() => (float)(rng.NextDouble() * 2.0 - 1.0);
    static float[] Buf(float seconds) => new float[Mathf.CeilToInt(seconds * SR)];
    static float T(int i) => i / (float)SR;

    static void Add(string name, float[] d, float peak = 0.9f)
    {
        float m = 0f;
        for (int i = 0; i < d.Length; i++) m = Mathf.Max(m, Mathf.Abs(d[i]));
        if (m > 0f) for (int i = 0; i < d.Length; i++) d[i] *= peak / m;
        // tiny fade at both ends to avoid clicks
        int f = Mathf.Min(64, d.Length / 4);
        for (int i = 0; i < f; i++) { float k = i / (float)f; d[i] *= k; d[d.Length - 1 - i] *= k; }
        var c = AudioClip.Create(name, d.Length, 1, SR, false);
        c.SetData(d, 0);
        clips[name] = c;
    }

    /// <summary>Simple state-variable filter state.</summary>
    struct SVF
    {
        float low, band;
        public float Process(float x, float cutoff, float q, out float lowOut, out float highOut)
        {
            float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(cutoff, SR * 0.2f) / SR);
            float high = x - low - q * band;
            band += f * high;
            low += f * band;
            lowOut = low;
            highOut = high;
            return band;
        }
    }

    static float Saw(float phase) => 2f * (phase - Mathf.Floor(phase + 0.5f));

    static void Generate()
    {
        clips = new Dictionary<string, AudioClip>();

        // Sword swing: band-passed noise sweeping up then down.
        {
            var d = Buf(0.24f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i) / 0.24f;
                float cut = Mathf.Lerp(700f, 3200f, Mathf.Sin(t * Mathf.PI));
                float env = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI) * Mathf.Exp(-t * 1.5f);
                d[i] = f.Process(Rnd(), cut, 0.6f, out _, out _) * env;
            }
            Add("swing", d, 0.55f);
        }
        // Dash: shorter, lower whoosh.
        {
            var d = Buf(0.28f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i) / 0.28f;
                float cut = Mathf.Lerp(400f, 1800f, Mathf.Sin(t * Mathf.PI));
                float env = Mathf.Sin(t * Mathf.PI);
                d[i] = f.Process(Rnd(), cut, 0.5f, out _, out _) * env;
            }
            Add("dash", d, 0.6f);
        }
        // Parry: metallic, inharmonic partials + bright transient. The signature sound.
        {
            var d = Buf(1.1f); var f = new SVF();
            float[] fr = { 1250f, 1250f * 2.76f, 1250f * 5.40f, 1250f * 8.93f, 1250f * 1.51f };
            float[] am = { 1f, 0.55f, 0.32f, 0.18f, 0.35f };
            float[] dc = { 3.2f, 4.5f, 7f, 10f, 5f };
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                float s = 0f;
                for (int k = 0; k < fr.Length; k++) s += Mathf.Sin(2f * Mathf.PI * fr[k] * t) * am[k] * Mathf.Exp(-t * dc[k]);
                f.Process(Rnd(), 5000f, 0.7f, out _, out float hi);
                s += hi * 2.2f * Mathf.Exp(-t * 90f);
                s += Mathf.Sin(2f * Mathf.PI * 160f * t) * 1.2f * Mathf.Exp(-t * 30f);
                d[i] = s;
            }
            Add("parry", d, 0.95f);
        }
        // Block: dull thud with a little metal.
        {
            var d = Buf(0.4f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                f.Process(Rnd(), 1400f, 0.8f, out float lo, out _);
                d[i] = lo * 1.6f * Mathf.Exp(-t * 22f)
                     + Mathf.Sin(2f * Mathf.PI * 130f * t) * Mathf.Exp(-t * 14f)
                     + Mathf.Sin(2f * Mathf.PI * 880f * t) * 0.25f * Mathf.Exp(-t * 12f);
            }
            Add("block", d, 0.85f);
        }
        // Player hurt: heavy low impact.
        {
            var d = Buf(0.5f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                f.Process(Rnd(), 700f, 0.9f, out float lo, out _);
                float s = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(110f, 60f, t * 2f) * t) * Mathf.Exp(-t * 7f) + lo * 2f * Mathf.Exp(-t * 14f);
                d[i] = (float)System.Math.Tanh(s * 2.5f);
            }
            Add("hurt", d, 0.9f);
        }
        // Sword on stone/iron.
        {
            var d = Buf(0.18f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                float b = f.Process(Rnd(), 2600f, 0.4f, out _, out _);
                d[i] = b * Mathf.Exp(-t * 35f) + Mathf.Sin(2f * Mathf.PI * 620f * t) * 0.5f * Mathf.Exp(-t * 30f);
            }
            Add("swordhit", d, 0.7f);
        }
        // Jump / land / mantle.
        {
            var d = Buf(0.14f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                f.Process(Rnd(), 900f, 1f, out float lo, out _);
                d[i] = lo * Mathf.Sin(Mathf.Clamp01(t / 0.14f) * Mathf.PI);
            }
            Add("jump", d, 0.35f);
        }
        {
            var d = Buf(0.25f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                f.Process(Rnd(), 500f, 1f, out float lo, out _);
                d[i] = lo * Mathf.Exp(-t * 25f) + Mathf.Sin(2f * Mathf.PI * 75f * t) * Mathf.Exp(-t * 18f);
            }
            Add("land", d, 0.5f);
        }
        // Slide: long rough scrape.
        {
            var d = Buf(0.7f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i) / 0.7f;
                float b = f.Process(Rnd(), 1100f + 400f * Mathf.Sin(t * 40f), 0.5f, out _, out _);
                d[i] = b * Mathf.Min(1f, t * 12f) * (1f - t);
            }
            Add("slide", d, 0.45f);
        }
        // Glint ("ting"): the parry timing cue, 0.3 s before impact.
        {
            var d = Buf(0.45f);
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                d[i] = (Mathf.Sin(2f * Mathf.PI * 3150f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 4720f * t) + 0.25f * Mathf.Sin(2f * Mathf.PI * 6300f * t)) * Mathf.Exp(-t * 11f);
            }
            Add("glint", d, 0.8f);
        }
        // Boss windup growl (normal attack).
        {
            var d = Buf(0.8f); var f = new SVF();
            float ph = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i) / 0.8f;
                ph += Mathf.Lerp(52f, 78f, t) / SR;
                f.Process(Saw(ph) + Rnd() * 0.15f, 380f, 0.7f, out float lo, out _);
                d[i] = lo * Mathf.Sin(t * Mathf.PI);
            }
            Add("warn", d, 0.8f);
        }
        // Perilous: horn burst + dissonant growl. Clearly different from the normal growl.
        {
            var d = Buf(1.0f); var f = new SVF();
            float p1 = 0f, p2 = 0f, p3 = 0f, p4 = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                p1 += 220f / SR; p2 += 233f / SR; p3 += 44f / SR; p4 += 46.5f / SR;
                float horn = (Mathf.Sign(Mathf.Sin(2f * Mathf.PI * p1)) + Mathf.Sign(Mathf.Sin(2f * Mathf.PI * p2))) * 0.5f;
                f.Process(horn, 1500f, 0.8f, out float hornLo, out _);
                float hornEnv = Mathf.Clamp01(t / 0.02f) * Mathf.Exp(-t * 4f);
                float growl = (Saw(p3) + Saw(p4)) * 0.6f * Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                d[i] = hornLo * hornEnv * 1.3f + growl;
            }
            Add("warn_peril", d, 0.9f);
        }
        // Big impact (slam, stomp).
        {
            var d = Buf(1.4f); var f = new SVF(); var g = new SVF();
            float ph = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                ph += Mathf.Lerp(85f, 38f, Mathf.Clamp01(t * 2f)) / SR;
                f.Process(Rnd(), 320f, 0.9f, out float lo, out _);
                g.Process(Rnd(), 3000f, 0.6f, out _, out float hi);
                float s = Mathf.Sin(2f * Mathf.PI * ph) * 1.4f * Mathf.Exp(-t * 2.8f) + lo * 2.5f * Mathf.Exp(-t * 3.5f) + hi * 0.8f * Mathf.Exp(-t * 40f);
                d[i] = (float)System.Math.Tanh(s * 1.8f);
            }
            Add("impact", d, 0.95f);
        }
        // Boss footstep.
        {
            var d = Buf(0.55f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                f.Process(Rnd(), 220f, 1f, out float lo, out _);
                d[i] = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(70f, 45f, t * 2f) * t) * Mathf.Exp(-t * 9f) + lo * 2f * Mathf.Exp(-t * 10f);
            }
            Add("step", d, 0.8f);
        }
        // Posture break: crackle + boom + ring.
        {
            var d = Buf(1.3f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                f.Process(Rnd(), 4000f, 0.5f, out _, out float hi);
                float crackle = (rng.NextDouble() < 0.004 * Mathf.Exp(-t * 4f) ? Rnd() * 8f : 0f);
                d[i] = hi * 1.2f * Mathf.Exp(-t * 18f) + crackle
                     + Mathf.Sin(2f * Mathf.PI * 58f * t) * 1.3f * Mathf.Exp(-t * 3f)
                     + Mathf.Sin(2f * Mathf.PI * 415f * t) * 0.4f * Mathf.Exp(-t * 2.5f);
            }
            Add("break", d, 0.95f);
        }
        // Execution: rising whoosh then a heavy hit with a high shimmer.
        {
            var d = Buf(1.6f); var f = new SVF(); var g = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                float pre = t < 0.18f ? f.Process(Rnd(), Mathf.Lerp(500f, 4000f, t / 0.18f), 0.5f, out _, out _) * (t / 0.18f) : 0f;
                float tt = Mathf.Max(0f, t - 0.18f);
                g.Process(Rnd(), 600f, 0.9f, out float lo, out _);
                float hit = t >= 0.18f
                    ? Mathf.Sin(2f * Mathf.PI * 55f * tt) * 1.5f * Mathf.Exp(-tt * 3f) + lo * 2.2f * Mathf.Exp(-tt * 6f)
                      + (Mathf.Sin(2f * Mathf.PI * 2093f * tt) + Mathf.Sin(2f * Mathf.PI * 3136f * tt)) * 0.3f * Mathf.Exp(-tt * 2.2f)
                    : 0f;
                d[i] = (float)System.Math.Tanh((pre + hit) * 1.5f);
            }
            Add("execute", d, 0.95f);
        }
        // Boss roar.
        {
            var d = Buf(2.2f); var f = new SVF(); var g = new SVF();
            float p1 = 0f, p2 = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                float vib = Mathf.Sin(2f * Mathf.PI * 6f * t) * 5f;
                p1 += (68f + vib) / SR; p2 += (103f + vib * 1.4f) / SR;
                float src = Saw(p1) + Saw(p2) * 0.7f + Rnd() * 0.5f;
                float formant = f.Process(src, 520f + 120f * Mathf.Sin(t * 3f), 0.35f, out _, out _);
                g.Process(src, 300f, 0.8f, out float lo, out _);
                float env = Mathf.Clamp01(t / 0.25f) * Mathf.Clamp01((2.2f - t) / 0.8f);
                d[i] = (float)System.Math.Tanh((formant * 1.5f + lo) * env * 1.6f);
            }
            Add("roar", d, 0.95f);
        }
        // Core hum: seamless 2 s loop with a heartbeat ("lub-dub" once per second).
        {
            var d = new float[SR * 2];
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                float beatT = t % 1f;
                float beat = Mathf.Exp(-beatT * 14f) + 0.7f * Mathf.Exp(-Mathf.Max(0f, beatT - 0.22f) * 14f) * (beatT > 0.22f ? 1f : 0f);
                float tone = Mathf.Sin(2f * Mathf.PI * 110f * t) * 0.6f + Mathf.Sin(2f * Mathf.PI * 165f * t) * 0.3f + Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.8f;
                d[i] = tone * (0.25f + beat);
            }
            var c = AudioClip.Create("hum", d.Length, 1, SR, false);
            float m = 0f; foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < d.Length; i++) d[i] *= 0.8f / m;
            c.SetData(d, 0);
            clips["hum"] = c;
        }
        // Ambience: wind, seamless loop.
        {
            int n = SR * 6, fade = SR / 2;
            var a = new float[n + fade]; var f = new SVF();
            for (int i = 0; i < a.Length; i++)
            {
                float t = T(i);
                float cut = 350f + 250f * Mathf.Sin(t * 0.9f) + 120f * Mathf.Sin(t * 2.3f);
                a[i] = f.Process(Rnd(), cut, 0.3f, out _, out _) * (0.6f + 0.4f * Mathf.Sin(t * 0.7f));
            }
            var d = new float[n];
            for (int i = 0; i < n; i++) d[i] = a[i];
            for (int i = 0; i < fade; i++) { float k = i / (float)fade; d[i] = a[i] * k + a[n + i] * (1f - k); }
            float m = 0f; foreach (var v in d) m = Mathf.Max(m, Mathf.Abs(v));
            for (int i = 0; i < n; i++) d[i] *= 0.7f / m;
            var c = AudioClip.Create("ambience", n, 1, SR, false);
            c.SetData(d, 0);
            clips["ambience"] = c;
        }
        // Heal.
        {
            var d = Buf(0.7f);
            float ph = 0f;
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i) / 0.7f;
                ph += Mathf.Lerp(420f, 840f, t) / SR;
                d[i] = (Mathf.Sin(2f * Mathf.PI * ph) + 0.4f * Mathf.Sin(4f * Mathf.PI * ph)) * Mathf.Sin(t * Mathf.PI);
            }
            Add("heal", d, 0.5f);
        }
        // Core shatter: glassy partials.
        {
            var d = Buf(1.0f);
            var fr = new float[14]; var dc = new float[14];
            for (int k = 0; k < fr.Length; k++) { fr[k] = 1500f + (float)rng.NextDouble() * 5500f; dc[k] = 4f + (float)rng.NextDouble() * 10f; }
            var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i);
                float s = 0f;
                for (int k = 0; k < fr.Length; k++) s += Mathf.Sin(2f * Mathf.PI * fr[k] * t) * Mathf.Exp(-t * dc[k]) * 0.2f;
                f.Process(Rnd(), 6000f, 0.6f, out _, out float hi);
                d[i] = s + hi * Mathf.Exp(-t * 20f);
            }
            Add("shatter", d, 0.8f);
        }
        // Dodge (i-frames avoided a hit).
        {
            var d = Buf(0.2f); var f = new SVF();
            for (int i = 0; i < d.Length; i++)
            {
                float t = T(i) / 0.2f;
                d[i] = f.Process(Rnd(), Mathf.Lerp(3000f, 800f, t), 0.5f, out _, out _) * Mathf.Sin(t * Mathf.PI);
            }
            Add("dodge", d, 0.4f);
        }
    }
}
