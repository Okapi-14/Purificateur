#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>
/// Effets d'ambiance du pack Paris 1890 : pluie + éclaboussures, poussière lumineuse, rayons de lumière,
/// halos des lampes, matériaux mouillés et scène de démonstration.
/// </summary>
public static class Paris1890FX
{
    const string Root = "Assets/Paris1890";
    const string FxDir = Root + "/FX";

    public static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{FxDir}/M_FX_{name}.mat");

    static Color H(float r, float g, float b, float k, float a = 1f) => new Color(r * k, g * k, b * k, a);

    // ------------------------------------------------------------------ textures, matériaux, mesh
    public static void CreateAssets()
    {
        Directory.CreateDirectory(FxDir);
        foreach (var n in new[] { "Halo", "Goutte", "Poussiere", "Eclabousse", "Rayon" })
        {
            var ti = AssetImporter.GetAtPath($"{Root}/Textures/FX_{n}.png") as TextureImporter;
            if (ti == null) continue;
            ti.alphaSource = TextureImporterAlphaSource.FromInput;
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }
        var sh = Shader.Find("Paris1890/FX Additif");
        if (sh == null) { Debug.LogError("[Paris 1890] Shader Paris1890/FX Additif introuvable"); return; }
        FxMat(sh, "Halo", H(1f, 0.55f, 0.22f, 2.2f), true, 1.5f, 0f);
        FxMat(sh, "Rayon", H(0.55f, 0.7f, 1f, 0.9f, 0.45f), false, 4f, 1f);
        FxMat(sh, "Goutte", new Color(0.75f, 0.85f, 1f, 0.5f), false, 0.6f, 0f);
        FxMat(sh, "Eclabousse", new Color(0.75f, 0.85f, 1f, 0.6f), false, 0.3f, 0f);
        FxMat(sh, "Poussiere", H(1f, 0.85f, 0.6f, 1.6f), false, 0.5f, 0f);
        RayonMesh();
    }

    static void FxMat(Shader sh, string n, Color c, bool billboard, float nearFade, float edge)
    {
        var path = $"{FxDir}/M_FX_{n}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
        m.shader = sh;
        m.SetTexture("_MainTex", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/FX_{n}.png"));
        m.SetColor("_Color", c);
        m.SetFloat("_Billboard", billboard ? 1f : 0f);
        m.SetFloat("_NearFade", nearFade);
        m.SetFloat("_EdgeFade", edge);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
    }

    /// Faisceau : 3 plans croisés en trapèze, source en haut (y = 0), longueur 1 vers le bas.
    static void RayonMesh()
    {
        var path = $"{FxDir}/Rayon_Mesh.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        bool isNew = mesh == null;
        if (isNew) mesh = new Mesh();
        mesh.Clear();
        mesh.name = "Rayon_Mesh";
        var v = new Vector3[12]; var n = new Vector3[12]; var uv = new Vector2[12]; var t = new int[18];
        for (int p = 0; p < 3; p++)
        {
            var rot = Quaternion.Euler(0f, p * 60f, 0f);
            var right = rot * Vector3.right; var normal = rot * Vector3.forward;
            int o = p * 4;
            v[o + 0] = -right * 0.25f; v[o + 1] = right * 0.25f;
            v[o + 2] = right * 1.0f + Vector3.down; v[o + 3] = -right * 1.0f + Vector3.down;
            uv[o + 0] = new Vector2(0, 1); uv[o + 1] = new Vector2(1, 1); uv[o + 2] = new Vector2(1, 0); uv[o + 3] = new Vector2(0, 0);
            for (int k = 0; k < 4; k++) n[o + k] = normal;
            int ti = p * 6;
            t[ti] = o; t[ti + 1] = o + 1; t[ti + 2] = o + 2; t[ti + 3] = o; t[ti + 4] = o + 2; t[ti + 5] = o + 3;
        }
        mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.triangles = t;
        mesh.RecalculateBounds();
        if (isNew) AssetDatabase.CreateAsset(mesh, path); else EditorUtility.SetDirty(mesh);
    }

    // ------------------------------------------------------------------ halo pour les lampes
    public static void AddHalo(Transform parent, float size)
    {
        var h = GameObject.CreatePrimitive(PrimitiveType.Quad);
        h.name = "Halo";
        Object.DestroyImmediate(h.GetComponent<Collider>());
        h.transform.SetParent(parent, false);
        h.transform.localPosition = Vector3.zero;
        h.transform.localScale = Vector3.one * size;
        var r = h.GetComponent<MeshRenderer>();
        r.sharedMaterial = Mat("Halo");
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
    }

    // ------------------------------------------------------------------ prefabs d'effets
    public static void CreatePrefabs()
    {
        Save(Pluie(), "FX_Pluie");
        Save(Poussiere(), "FX_Poussiere_Lumineuse");
        Save(Rayon(), "FX_Rayon_Lumiere");
        var halo = new GameObject("FX_Halo"); AddHalo(halo.transform, 1.5f); Save(halo, "FX_Halo");
    }

    static void Save(GameObject go, string name)
    {
        PrefabUtility.SaveAsPrefabAsset(go, $"{FxDir}/{name}.prefab");
        Object.DestroyImmediate(go);
    }

    static GameObject Pluie()
    {
        var go = new GameObject("FX_Pluie");
        go.AddComponent<Paris1890SuiviCamera>();
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.duration = 5f; main.prewarm = true; main.playOnAwake = true;
        main.startLifetime = 1.3f; main.startSpeed = 0f; main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.03f);
        main.startColor = new Color(0.8f, 0.88f, 1f, 0.55f);
        main.maxParticles = 9000; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = 6000f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(36f, 0.5f, 36f);
        var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
        vel.x = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
        vel.y = new ParticleSystem.MinMaxCurve(-17f, -20f);
        vel.z = new ParticleSystem.MinMaxCurve(0.1f, 0.3f);
        var col = ps.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World;
        col.mode = ParticleSystemCollisionMode.Collision3D; col.quality = ParticleSystemCollisionQuality.Medium;
        col.lifetimeLoss = 1f; col.bounce = 0f; col.radiusScale = 1f; col.maxCollisionShapes = 64;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = 0.035f; r.lengthScale = 2f;
        r.sharedMaterial = Mat("Goutte"); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;

        // éclaboussures au sol (sous-émetteur déclenché par la collision)
        var sgo = new GameObject("Eclaboussures"); sgo.transform.SetParent(go.transform, false);
        var sps = sgo.AddComponent<ParticleSystem>();
        sps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var sm = sps.main;
        sm.startLifetime = 0.28f; sm.startSpeed = 0f; sm.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
        sm.startColor = new Color(0.8f, 0.88f, 1f, 0.6f); sm.maxParticles = 4000;
        sm.simulationSpace = ParticleSystemSimulationSpace.World; sm.playOnAwake = false;
        var sem = sps.emission; sem.rateOverTime = 0f; sem.SetBursts(new[] { new ParticleSystem.Burst(0f, 1) });
        var ssh = sps.shape; ssh.enabled = false;
        var sol = sps.sizeOverLifetime; sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.3f, 1f, 1.4f));
        var scol = sps.colorOverLifetime; scol.enabled = true; scol.color = Fade(0f, 0.85f);
        var sr = sgo.GetComponent<ParticleSystemRenderer>();
        sr.renderMode = ParticleSystemRenderMode.HorizontalBillboard; sr.sharedMaterial = Mat("Eclabousse");
        sr.shadowCastingMode = ShadowCastingMode.Off; sr.receiveShadows = false;
        var sub = ps.subEmitters; sub.enabled = true;
        sub.AddSubEmitter(sps, ParticleSystemSubEmitterType.Collision, ParticleSystemSubEmitterProperties.InheritNothing);
        return go;
    }

    static ParticleSystem.MinMaxGradient Fade(float fadeIn, float fadeOutStart)
    {
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(fadeIn > 0 ? 0f : 1f, 0f), new GradientAlphaKey(1f, Mathf.Max(fadeIn, 0.01f)),
                          new GradientAlphaKey(1f, fadeOutStart), new GradientAlphaKey(0f, 1f) });
        return new ParticleSystem.MinMaxGradient(g);
    }

    static GameObject Poussiere()
    {
        var go = new GameObject("FX_Poussiere_Lumineuse");
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true; main.prewarm = true; main.playOnAwake = true; main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f); main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.75f, 0.45f, 0.9f), new Color(0.6f, 0.75f, 1f, 0.7f));
        main.maxParticles = 500; main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = ps.emission; em.rateOverTime = 45f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Box; shape.scale = new Vector3(14f, 6f, 14f);
        var noise = ps.noise; noise.enabled = true; noise.strength = 0.25f; noise.frequency = 0.3f;
        var col = ps.colorOverLifetime; col.enabled = true; col.color = Fade(0.2f, 0.75f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard; r.sharedMaterial = Mat("Poussiere");
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        return go;
    }

    static GameObject Rayon()
    {
        var go = new GameObject("FX_Rayon_Lumiere");
        go.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>($"{FxDir}/Rayon_Mesh.asset");
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Mat("Rayon"); r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        go.transform.localScale = new Vector3(3f, 18f, 3f);
        return go;
    }

    // ------------------------------------------------------------------ scène de démonstration
    [MenuItem("Tools/Paris 1890/Créer la scène de démo (rue sous la pluie)")]
    public static void DemoScene()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>($"{FxDir}/FX_Pluie.prefab") == null)
            Paris1890Setup.Install();
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        string P = Root + "/Prefabs/";

        // rue le long de X : façades à z = ±6 tournées vers la rue
        for (int i = -4; i <= 4; i++)
        {
            Place(P + "Mouille/" + (i % 3 == 0 ? "Facade_Haussmann_Travee_Eclairee" : "Facade_Haussmann_Travee") + "_Mouille.prefab",
                  new Vector3(i * 3.6f, 0, 6f), Vector3.back);
            Place(P + "Mouille/" + (i % 2 != 0 ? "Facade_Haussmann_Travee" : "Facade_Haussmann_Travee_Eclairee") + "_Mouille.prefab",
                  new Vector3(i * 3.6f, 0, -6f), Vector3.forward);
        }
        foreach (var z in new[] { -4.6f, 4.6f })
            Place(P + "Mouille/Facade_Haussmann_Travee_Mouille.prefab", new Vector3(18f, 0, z), Vector3.left);
        for (int x = -4; x <= 5; x++)
            for (int z = -1; z <= 1; z++)
                Place(P + "Mouille/Sol_Paves_4x4_Mouille.prefab", new Vector3(x * 4f, 0, z * 4f), null);
        foreach (var p in new[] { new Vector3(-8, 0, 4.4f), new Vector3(3.5f, 0, 4.4f), new Vector3(-2, 0, -4.4f), new Vector3(9.5f, 0, -4.4f) })
            Place(P + "Reverbere_Gaz.prefab", p, null);
        Place(P + "Mouille/Pilier_Brise_Mouille.prefab", new Vector3(6.5f, 0, -1f), null);
        Place(P + "Mouille/Pilier_Corniche_Mouille.prefab", new Vector3(-1.5f, 0, 3.4f), null);
        Place(P + "Mouille/Debris_Pierres_Mouille.prefab", new Vector3(7.6f, 0, 0.6f), null);
        Place(P + "Colonne_Morris.prefab", new Vector3(11f, 0, -3.2f), null);
        Place(P + "Banc_Public.prefab", new Vector3(-4.5f, 0, -4.6f), Vector3.forward);

        // contre-jour froid au bout de la rue + faisceau visible
        var spot = new GameObject("Contre_Jour").AddComponent<Light>();
        spot.type = LightType.Spot; spot.color = new Color(0.55f, 0.7f, 1f); spot.range = 70f; spot.spotAngle = 50f;
        spot.intensity = 60f; spot.shadows = LightShadows.Soft;
        spot.transform.position = new Vector3(30f, 11f, 0f);
        spot.transform.rotation = Quaternion.LookRotation(new Vector3(-4f, 0f, 0f) - spot.transform.position);
        var rayon = Place($"{FxDir}/FX_Rayon_Lumiere.prefab", new Vector3(19f, 13f, 0f), null);
        if (rayon != null)
        {
            rayon.transform.rotation = Quaternion.FromToRotation(Vector3.down, (new Vector3(-4f, 0f, 0f) - rayon.transform.position).normalized);
            rayon.transform.localScale = new Vector3(4f, 24f, 4f);
        }
        var moon = new GameObject("Lune").AddComponent<Light>();
        moon.type = LightType.Directional; moon.color = new Color(0.5f, 0.6f, 1f); moon.intensity = 0.25f; moon.shadows = LightShadows.Soft;
        moon.transform.rotation = Quaternion.Euler(35f, -60f, 0f);

        Place($"{FxDir}/FX_Pluie.prefab", Vector3.zero, null);
        Place($"{FxDir}/FX_Poussiere_Lumineuse.prefab", new Vector3(10f, 4f, 0f), null);

        RenderSettings.fog = true; RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = 0.035f;
        RenderSettings.fogColor = new Color(0.07f, 0.09f, 0.13f);
        RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.05f, 0.06f, 0.09f);
        RenderSettings.skybox = null;

        var probe = new GameObject("Reflets_Rue").AddComponent<ReflectionProbe>();
        probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.boxProjection = true; probe.size = new Vector3(40f, 24f, 14f); probe.transform.position = new Vector3(0f, 1.5f, 0f);
        probe.center = new Vector3(0f, 10f, 0f);

        var camGo = new GameObject("Main Camera"); camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>(); camGo.AddComponent<AudioListener>();
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = RenderSettings.fogColor; cam.fieldOfView = 55f;
        camGo.transform.position = new Vector3(-14f, 1.6f, 0.8f);
        camGo.transform.rotation = Quaternion.LookRotation(new Vector3(6f, 3.5f, -0.4f) - camGo.transform.position);
        TryAddUrpPost(cam);

        Directory.CreateDirectory(Root + "/Scenes");
        EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), $"{Root}/Scenes/Demo_Rue_Pluie.unity");
        Debug.Log("[Paris 1890] Scène de démo créée : Scenes/Demo_Rue_Pluie.unity (lancer Play pour la pluie)");
    }

    /// Instancie un prefab ; si front est donné, tourne l'objet pour que sa face avant regarde dans cette direction.
    static GameObject Place(string path, Vector3 pos, Vector3? front)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (asset == null) { Debug.LogWarning("[Paris 1890] introuvable : " + path); return null; }
        var g = (GameObject)PrefabUtility.InstantiatePrefab(asset);
        g.transform.position = pos;
        if (front.HasValue)
        {
            // les façades débordent vers l'arrière (toiture) : l'avant est opposé au centre des bounds
            var rs = g.GetComponentsInChildren<Renderer>();
            if (rs.Length > 0)
            {
                var b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
                var back = b.center - pos; back.y = 0;
                if (back.sqrMagnitude > 1e-4f)
                {
                    var cur = -back.normalized;
                    var want = front.Value; want.y = 0;
                    g.transform.Rotate(0f, Vector3.SignedAngle(cur, want, Vector3.up), 0f, Space.World);
                }
            }
        }
        return g;
    }

    // ------------------------------------------------------------------ post-process URP (par réflexion : compile sans URP)
    static void TryAddUrpPost(Camera cam)
    {
        const string core = ", Unity.RenderPipelines.Core.Runtime", urp = ", Unity.RenderPipelines.Universal.Runtime";
        var volT = Type.GetType("UnityEngine.Rendering.Volume" + core);
        var profT = Type.GetType("UnityEngine.Rendering.VolumeProfile" + core);
        var bloomT = Type.GetType("UnityEngine.Rendering.Universal.Bloom" + urp);
        var toneT = Type.GetType("UnityEngine.Rendering.Universal.Tonemapping" + urp);
        var vigT = Type.GetType("UnityEngine.Rendering.Universal.Vignette" + urp);
        var caT = Type.GetType("UnityEngine.Rendering.Universal.ColorAdjustments" + urp);
        var camDataT = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData" + urp);
        if (volT == null || profT == null || bloomT == null)
        {
            Debug.Log("[Paris 1890] URP absent : ajoute toi-même bloom + tonemapping ACES + vignette dans ton post-process.");
            return;
        }
        try
        {
            var profile = ScriptableObject.CreateInstance(profT);
            var ppath = $"{Root}/Scenes/Demo_PostProcess.asset";
            Directory.CreateDirectory(Root + "/Scenes");
            AssetDatabase.DeleteAsset(ppath);
            AssetDatabase.CreateAsset(profile, ppath);
            var add = profT.GetMethod("Add", new[] { typeof(Type), typeof(bool) });
            object Comp(Type t) { var c = add.Invoke(profile, new object[] { t, true }); AssetDatabase.AddObjectToAsset((Object)c, profile); return c; }

            var bloom = Comp(bloomT);
            SetParam(bloom, "intensity", 1.4f); SetParam(bloom, "threshold", 0.85f); SetParam(bloom, "scatter", 0.75f);
            if (toneT != null) { var tm = Comp(toneT); SetParam(tm, "mode", "ACES"); }
            if (vigT != null) { var vg = Comp(vigT); SetParam(vg, "intensity", 0.32f); }
            if (caT != null) { var ca = Comp(caT); SetParam(ca, "contrast", 18f); SetParam(ca, "saturation", -12f); }
            EditorUtility.SetDirty(profile);

            var vgo = new GameObject("PostProcess_Global");
            var vol = vgo.AddComponent(volT);
            SetMember(vol, "isGlobal", true);
            SetMember(vol, "sharedProfile", profile);
            if (camDataT != null)
            {
                var cd = cam.GetComponent(camDataT) ?? cam.gameObject.AddComponent(camDataT);
                SetMember(cd, "renderPostProcessing", true);
            }
            AssetDatabase.SaveAssets();
        }
        catch (Exception e) { Debug.LogWarning("[Paris 1890] Post-process non créé : " + e.Message); }
    }

    static void SetParam(object comp, string field, object val)
    {
        var f = comp.GetType().GetField(field);
        if (f == null) return;
        var p = f.GetValue(comp);
        var vp = p.GetType().GetProperty("value");
        object v = vp.PropertyType.IsEnum ? Enum.Parse(vp.PropertyType, val.ToString()) : Convert.ChangeType(val, vp.PropertyType);
        vp.SetValue(p, v);
        p.GetType().GetProperty("overrideState")?.SetValue(p, true);
    }

    static void SetMember(object o, string name, object val)
    {
        var t = o.GetType();
        var pr = t.GetProperty(name);
        if (pr != null && pr.CanWrite) { pr.SetValue(o, val); return; }
        t.GetField(name)?.SetValue(o, val);
    }
}
#endif
