using UnityEngine;

/// <summary>
/// Explosion d'énergie bleue en pétales et flocons : pétales qui tournoient en 3D, flocons scintillants,
/// halo d'éclair. Tout est créé par code (pas de prefab), et se détruit tout seul.
/// scale = 1 pour le cœur broyé, 0.2 à 0.3 pour les petits éclats (changement de phase).
/// </summary>
public static class PetalBurst
{
    static Mesh petal;

    public static GameObject Spawn(Vector3 pos, Material petalMat, Material flakeMat, Material haloMat, float scale)
    {
        var root = new GameObject("PetalesBleus");
        root.transform.position = pos;
        int petals = Mathf.RoundToInt(420 * scale), flakes = Mathf.RoundToInt(300 * scale);
        if (petalMat && petals > 0) Petals(root.transform, petalMat, petals, scale);
        if (flakeMat && flakes > 0) Flakes(root.transform, flakeMat, flakes, scale);
        if (haloMat) Halo(root.transform, haloMat, scale);
        Object.Destroy(root, 12f);
        return root;
    }

    static ParticleSystem Make(Transform parent, string name, Material m, int max)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.duration = 1f;
        main.playOnAwake = false;
        main.maxParticles = max;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)max) });
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    static void Petals(Transform parent, Material m, int count, float scale)
    {
        var ps = Make(parent, "Petales", m, count);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(3.5f, 6.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 7.5f * Mathf.Lerp(0.6f, 1f, scale));
        main.startSize = new ParticleSystem.MinMaxCurve(0.045f, 0.11f);
        main.startRotation3D = true;
        main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0.045f;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.55f, 0.82f, 1f), new Color(0.2f, 0.45f, 1f));
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.08f;
        var lim = ps.limitVelocityOverLifetime;
        lim.enabled = true;
        lim.limit = 0.7f;
        lim.dampen = 0.09f;
        var nz = ps.noise;
        nz.enabled = true;
        nz.strength = 0.9f;
        nz.frequency = 0.45f;
        nz.scrollSpeed = 0.35f;
        nz.quality = ParticleSystemNoiseQuality.Medium;
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.separateAxes = true;
        rot.x = new ParticleSystem.MinMaxCurve(-4f, 4f);
        rot.y = new ParticleSystem.MinMaxCurve(-3f, 3f);
        rot.z = new ParticleSystem.MinMaxCurve(-2f, 2f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(0.9f, 0.97f, 1f), 0f), new GradientColorKey(Color.white, 0.15f), new GradientColorKey(new Color(0.5f, 0.7f, 1f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = PetalMesh();
        r.alignment = ParticleSystemRenderSpace.World;
        ps.Play();
    }

    static void Flakes(Transform parent, Material m, int count, float scale)
    {
        var ps = Make(parent, "Flocons", m, count);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 5f * Mathf.Lerp(0.6f, 1f, scale));
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.07f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.gravityModifier = 0.02f;
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 0.85f, 1f), new Color(0.3f, 0.55f, 1f));
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.15f;
        var lim = ps.limitVelocityOverLifetime;
        lim.enabled = true;
        lim.limit = 0.5f;
        lim.dampen = 0.08f;
        var nz = ps.noise;
        nz.enabled = true;
        nz.strength = 0.6f;
        nz.frequency = 0.6f;
        nz.scrollSpeed = 0.2f;
        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.5f, 0.75f, 1f), 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.05f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.5f, 0.8f), new Keyframe(1f, 0.2f)));
        ps.Play();
    }

    static void Halo(Transform parent, Material m, float scale)
    {
        var ps = Make(parent, "Halo", m, 3);
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(1.2f * Mathf.Lerp(0.5f, 1f, scale), 2.6f * Mathf.Lerp(0.5f, 1f, scale));
        main.startColor = new Color(0.5f, 0.8f, 1f, 1f);
        var sh = ps.shape;
        sh.enabled = false;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.4f, 0.7f, 1f), 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var sz = ps.sizeOverLifetime;
        sz.enabled = true;
        sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(1f, 1.4f)));
        ps.Play();
    }

    /// <summary>Pétale légèrement creusé (deux triangles pliés), UV sur la texture FX_Petale.</summary>
    static Mesh PetalMesh()
    {
        if (petal) return petal;
        petal = new Mesh { name = "Petale" };
        petal.vertices = new[]
        {
            new Vector3(0f, -0.5f, 0f), new Vector3(-0.3f, 0f, 0.06f), new Vector3(0f, 0f, -0.04f),
            new Vector3(0.3f, 0f, 0.06f), new Vector3(0f, 0.5f, 0f),
        };
        petal.uv = new[] { new Vector2(0.5f, 0f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 1f) };
        petal.triangles = new[] { 0, 1, 2, 0, 2, 3, 2, 1, 4, 3, 2, 4 };
        petal.RecalculateNormals();
        petal.RecalculateBounds();
        return petal;
    }
}
