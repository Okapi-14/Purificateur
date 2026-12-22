using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.PostProcessing;

/// <summary>
/// "Paris 1890" rainy-night pass on top of the cemetery arena (Lies of P mood): Haussmann facades
/// around the enclosure, wet ground, rain, lamp halos, cold back-light shafts through the chapel,
/// fog, realtime reflections and post-processing (bloom, ACES, vignette).
/// Visual only: no gameplay collider of the arena is moved or removed.
/// Called by ArenaBuilder.BuildScene once the arena and the player exist.
/// </summary>
public static class ArenaAmbiance
{
    const string P = "Assets/Paris1890/Prefabs/";
    const string FX = "Assets/Paris1890/FX/";
    const string MatDir = "Assets/Materials";

    // Front line of the facade ring (the enclosure wall is at 45 m, the invisible limit at 46.4 m).
    const float Ring = 56f;

    static Transform root;

    // Background buildings: the arena lights skip this layer, so they never add forward passes on 1.5 M facade triangles.
    public const int CityLayer = 9;
    const int ArenaLightMask = ~(1 << CityLayer);

    public static readonly Color Fog = new Color(0.075f, 0.09f, 0.12f);

    public static void Apply(Transform envRoot, Camera playerCam, Camera viewModelCam)
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(FX + "FX_Pluie.prefab") == null)
            Paris1890Setup.Install();

        root = new GameObject("Ambiance_Paris1890").transform;
        root.SetParent(envRoot, false);

        Atmosphere(playerCam);
        WetGround(envRoot);
        Facades(envRoot);
        StreetProps();
        LampHalos(envRoot);
        LightShafts();
        ArenaLighting();
        Rain();
        Reflections();
        PostProcess(playerCam, viewModelCam);

        // Every local light inside the enclosure ignores the background buildings (forward add passes).
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            var p = l.transform.position;
            if (l.type != LightType.Directional && Mathf.Abs(p.x) < 47f && Mathf.Abs(p.z) < 47f) l.cullingMask &= ArenaLightMask;
        }
    }

    // ================================================================ sky, fog, moon

    static void Atmosphere(Camera cam)
    {
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.56f, 0.61f, 0.76f);
        RenderSettings.ambientEquatorColor = new Color(0.38f, 0.4f, 0.47f);
        RenderSettings.ambientGroundColor = new Color(0.08f, 0.08f, 0.1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.010f; // lighter so the giant boss reads from across the arena
        RenderSettings.fogColor = Fog;
        cam.backgroundColor = Fog;

        var moon = GameObject.Find("Lune")?.GetComponent<Light>();
        if (moon)
        {
            moon.color = new Color(0.55f, 0.65f, 1f);
            moon.intensity = 0.95f; // high, even moonlight: brighter arena without spots on the ground
            moon.shadowStrength = 0.85f;
            RenderSettings.sun = moon; // the knight's boss-only lights are brighter: keep the moon as the scene's sun
        }
    }

    // ================================================================ wet ground

    static void WetGround(Transform envRoot)
    {
        // Kit flagstones: same palette colours, darker and glossy (puddle look, reflects the lamps).
        var sol = envRoot.Find("Sol");
        var wet = new Dictionary<Material, Material>();
        if (sol)
            foreach (var r in sol.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.GetComponent<BoxCollider>()) continue; // physical floor box, hidden under the tiles
                var ms = r.sharedMaterials;
                for (int i = 0; i < ms.Length; i++) if (ms[i]) ms[i] = Wet(ms[i], wet);
                r.sharedMaterials = ms;
            }

        // Cobbled alleys become the Paris 1890 wet paving (4 m tiles, puddles), same lanes as before.
        var old = envRoot.Find("Allees");
        if (old) Object.DestroyImmediate(old.gameObject);
        var alleys = Group("Allees_Paves");
        for (float z = -46f; z <= 34f; z += 4f)
            foreach (float x in new[] { -2f, 2f })
                Tile(new Vector3(x, 0f, z), alleys);
        for (float x = -42f; x <= 42f; x += 4f)
            if (Mathf.Abs(x) > 4f)
                foreach (float z in new[] { -11f, -7f })
                    Tile(new Vector3(x, 0f, z), alleys);
    }

    static Material Wet(Material src, Dictionary<Material, Material> cache)
    {
        if (cache.TryGetValue(src, out var m)) return m;
        string path = MatDir + "/Wet_" + src.name + ".mat";
        m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
        else m.CopyPropertiesFromMaterial(src);
        if (m.HasProperty("_Color")) m.SetColor("_Color", m.GetColor("_Color") * 0.72f);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.6f);
        if (m.HasProperty("_GlossMapScale")) m.SetFloat("_GlossMapScale", 0.62f);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        cache[src] = m;
        return m;
    }

    static void Tile(Vector3 center, Transform parent)
    {
        // Top of the paving 2 cm above the floor (the player controller steps over it).
        var g = Spawn(P + "Mouille/Sol_Paves_4x4_Mouille", center, 0f, parent);
        if (!g) return;
        var b = Bounds(g);
        g.transform.position += new Vector3(center.x - b.center.x, 0.02f - b.max.y, center.z - b.center.z);
    }

    // ================================================================ city around the cemetery

    static void Facades(Transform envRoot)
    {
        // The NecroPOLY chunks behind the wall would be hidden by the buildings: drop them.
        var far = envRoot.Find("Enceinte/Cimetiere_Lointain");
        if (far) Object.DestroyImmediate(far.gameObject);

        var g = Group("Ville_Haussmann");
        const float module = 3.6f;
        int count = Mathf.FloorToInt(2f * Ring / module);
        float start = -(count - 1) * module / 2f;
        var rng = new System.Random(7);
        for (int side = 0; side < 4; side++)
        {
            // side 0: north row facing south, 1: south facing north, 2: east facing west, 3: west facing east
            Vector3 inward = side == 0 ? Vector3.back : side == 1 ? Vector3.forward : side == 2 ? Vector3.left : Vector3.right;
            for (int i = 0; i < count; i++)
            {
                float a = start + i * module;
                Vector3 pos = side < 2 ? new Vector3(a, 0f, -inward.z * Ring) : new Vector3(-inward.x * Ring, 0f, a);
                bool lit = rng.NextDouble() < 0.33;
                var f = Spawn(P + "Mouille/" + (lit ? "Facade_Haussmann_Travee_Eclairee_Mouille" : "Facade_Haussmann_Travee_Mouille"), pos, 0f, g);
                if (!f) continue;
                Face(f, pos, inward);
                // Background only: no physics, no shadows over the arena, GPU instancing instead of static batching.
                foreach (var c in f.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                foreach (var t in f.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
                foreach (var r in f.GetComponentsInChildren<MeshRenderer>(true)) r.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var t in f.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = CityLayer;
            }
        }
        foreach (var m in new[] { "M_PierreMouille", "M_Zinc", "M_Menuiserie", "M_Verre", "M_VerreLumiere", "M_Fonte", "M_PavesMouille", "M_Laiton" })
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Paris1890/Materials/" + m + ".mat");
            if (mat) { mat.enableInstancing = true; EditorUtility.SetDirty(mat); }
        }

        // Wet street between the enclosure wall and the buildings.
        var street = Group("Rue_Peripherique");
        for (float x = -Ring; x <= Ring; x += 4f)
            for (float z = -Ring; z <= Ring; z += 4f)
                if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) >= 47.5f) Tile(new Vector3(x, 0f, z), street);

        // A few gas lamps along the street, seen over the wall (their light stays outside).
        for (int side = 0; side < 4; side++)
            for (float a = -40f; a <= 40f; a += 20f)
            {
                Vector3 p = side == 0 ? new Vector3(a, 0f, Ring - 2.2f) : side == 1 ? new Vector3(a + 10f, 0f, -Ring + 2.2f)
                          : side == 2 ? new Vector3(Ring - 2.2f, 0f, a + 10f) : new Vector3(-Ring + 2.2f, 0f, a);
                var l = Spawn(P + "Reverbere_Gaz", p, 0f, street);
                if (l) foreach (var lt in l.GetComponentsInChildren<Light>(true)) { lt.shadows = LightShadows.None; lt.intensity = 1.4f; }
            }
    }

    /// Turns a pack model so its front faces `dir` (the roof overhangs to the back, as in the pack's demo).
    static void Face(GameObject g, Vector3 pos, Vector3 dir)
    {
        var b = Bounds(g);
        var back = b.center - pos; back.y = 0f;
        if (back.sqrMagnitude < 1e-4f) return;
        g.transform.Rotate(0f, Vector3.SignedAngle(-back.normalized, dir, Vector3.up), 0f, Space.World);
    }

    // ================================================================ props in decorative zones

    static void StreetProps()
    {
        var g = Group("Mobilier_1890");
        // Gas lamps inside the cemetery (sides of the spawn plaza, crossroads, mausoleum and chapel squares).
        Vector3[] lamps = { new Vector3(-6.5f, 0f, -40f), new Vector3(6.5f, 0f, -40f), new Vector3(-6f, 0f, -12.5f), new Vector3(6f, 0f, -12.5f),
                            new Vector3(-30.5f, 0f, -7.5f), new Vector3(-21.5f, 0f, -7.5f), new Vector3(-16f, 0f, 31f), new Vector3(16f, 0f, 31f) };
        // Seuls les deux de la place d'entrée (contre le mur sud) restent : plus de lampes plantées au milieu du terrain.
        for (int i = 0; i < 2; i++)
        {
            var l = TryPlace(P + "Reverbere_Gaz", lamps[i], 0f, g, 0.5f);
            if (!l) continue;
            foreach (var lt in l.GetComponentsInChildren<Light>(true))
            {
                lt.intensity = 1.3f; lt.range = 10f;
                lt.shadows = LightShadows.Soft;
            }
        }
        TryPlace(P + "Colonne_Morris", new Vector3(-38f, 0f, -28f), 0f, g, 1.2f);
        TryPlace(P + "Colonne_Morris", new Vector3(38.5f, 0f, -26f), 0f, g, 1.2f);
        Bench(new Vector3(-17f, 0f, -43.4f), Vector3.forward, g);
        Bench(new Vector3(16f, 0f, -43.4f), Vector3.forward, g);
        Bench(new Vector3(-43.4f, 0f, -24f), Vector3.right, g);
        Bench(new Vector3(43.4f, 0f, 16f), Vector3.left, g);
        Vector3[] debris = { new Vector3(-38f, 0f, 38f), new Vector3(40f, 0f, 38f), new Vector3(-40f, 0f, -40f), new Vector3(27f, 0f, -42f),
                             new Vector3(-12f, 0f, -24f), new Vector3(30f, 0f, 30f), new Vector3(-30f, 0f, 30f) };
        foreach (var d in debris) TryPlace(P + "Mouille/Debris_Pierres_Mouille", d, (d.x * 37f + d.z * 11f) % 360f, g, 0.6f);
        TryPlace(P + "Tonneau", new Vector3(-10.8f, 0f, -33.6f), 20f, g, 0.4f);
        TryPlace(P + "Caisse_Bois", new Vector3(-11.6f, 0f, -35.2f), 35f, g, 0.5f);
        TryPlace(P + "Caisse_Bois", new Vector3(12.6f, 0f, -34.4f), -15f, g, 0.5f);
        TryPlace(P + "Mouille/Pilier_Brise_Mouille", new Vector3(-37.5f, 0f, -38.5f), 25f, g, 1f);
        TryPlace(P + "Mouille/Pilier_Corniche_Mouille", new Vector3(38.5f, 0f, 38.5f), 0f, g, 1f);

        // Wall lanterns on both sides of the chapel gate (frame the boss from the spawn).
        foreach (float x in new[] { -5.4f, 5.4f })
        {
            var w = Spawn(P + "Lanterne_Murale", new Vector3(x, 4.2f, 33.1f), 0f, g);
            if (!w) continue;
            Face(w, w.transform.position, Vector3.back);
            var b = Bounds(w);
            w.transform.position += new Vector3(0f, 0f, 33.25f - b.max.z);
            foreach (var lt in w.GetComponentsInChildren<Light>(true)) { lt.intensity = 1.3f; lt.range = 10f; lt.shadows = LightShadows.None; }
        }
    }

    static void Bench(Vector3 pos, Vector3 front, Transform g)
    {
        var b = TryPlace(P + "Banc_Public", pos, 0f, g, 0.4f);
        if (b) Face(b, pos, front);
    }

    /// Places a prop only where it does not overlap the arena (gameplay blocks, graves, kit pieces) nor the fight lanes.
    static GameObject TryPlace(string path, Vector3 pos, float yaw, Transform parent, float radius)
    {
        if (new Vector2(pos.x, pos.z - 16f).magnitude < 10f) return null;  // boss start
        if (Mathf.Abs(pos.x) < 4.5f && pos.z < 2f && pos.z > -44f) return null; // central lane
        Physics.SyncTransforms();
        foreach (var c in Physics.OverlapBox(pos + Vector3.up * 1.6f, new Vector3(radius, 1.4f, radius)))
            if (c.gameObject.name != "Sol") { Debug.Log("[Ambiance] skipped " + path + " at " + pos + " (" + c.name + ")"); return null; }
        return Spawn(path, pos, yaw, parent);
    }

    // ================================================================ halos on the cemetery lanterns

    static void LampHalos(Transform envRoot)
    {
        var halo = AssetDatabase.LoadAssetAtPath<GameObject>(FX + "FX_Halo.prefab");
        var lamps = envRoot.Find("Lanternes");
        if (!lamps || !halo) return;
        foreach (var l in lamps.GetComponentsInChildren<Light>(false))
        {
            if (!l.enabled) continue;
            var h = (GameObject)PrefabUtility.InstantiatePrefab(halo, l.transform.parent);
            h.transform.position = l.transform.position;
            h.transform.localScale = Vector3.one * 1.3f / Mathf.Max(0.01f, l.transform.lossyScale.x);
            l.intensity = 1.1f;
            l.shadows = LightShadows.None; // shadows kept for the main spots only (fps)
            l.shadowNearPlane = 0.4f;
        }
        // Candles too, smaller.
        var decor = envRoot.Find("Decor_Sol");
        if (decor)
            foreach (var l in decor.GetComponentsInChildren<Light>(false))
            {
                if (!l.enabled) continue;
                var h = (GameObject)PrefabUtility.InstantiatePrefab(halo, l.transform.parent);
                h.transform.position = l.transform.position;
                h.transform.localScale = Vector3.one * 0.6f / Mathf.Max(0.01f, l.transform.lossyScale.x);
            }
    }

    // ================================================================ back-light shafts

    // ================================================================ readable lighting of the fight area

    /// Gas lamps along the alleys and around the fight zone + warm spots high on the facades,
    /// so the boss telegraphs stay readable everywhere while keeping the rainy-night contrast.
    static void ArenaLighting()
    {
        // Retour d'Antoine : les réverbères plantés sur le terrain et les gros spots faisaient des taches blanches au sol.
        // Maintenant : des lanternes accrochées aux murs du cimetière, et quelques lumières hautes, larges et douces.
        var g = Group("Eclairage_Arene");
        int placed = 0;
        foreach (float a in new[] { -30f, -10f, 10f, 30f })
        {
            if (WallLantern(new Vector3(a, 0f, 0f), Vector3.right, g)) placed++;
            if (WallLantern(new Vector3(a, 0f, 0f), Vector3.left, g)) placed++;
        }
        foreach (float a in new[] { -28f, 28f })
        {
            if (WallLantern(new Vector3(0f, 0f, a), Vector3.forward, g)) placed++;
            if (WallLantern(new Vector3(0f, 0f, a), Vector3.back, g)) placed++;
        }
        Debug.Log("[Ambiance] wall lanterns placed: " + placed);

        // Lumières hautes depuis les balcons : peu intenses, cône large au bord très doux (pas de flaque nette).
        var warm = new Color(1f, 0.74f, 0.5f);
        Spot("Spot_Place_Sud", new Vector3(-30f, 22f, -54f), new Vector3(-6f, 0f, -26f), 55f, 1.6f, warm, false);
        Spot("Spot_Arene_Boss", new Vector3(48f, 26f, 34f), new Vector3(4f, 0f, 10f), 60f, 2.0f, warm, true);
        Spot("Spot_Mausolee", new Vector3(-54f, 24f, 12f), new Vector3(-14f, 0f, 2f), 55f, 1.5f, warm, false);
        // Lune à travers les nuages : remplissage froid très large, sans ombre.
        var cold = new Color(0.6f, 0.72f, 1f);
        Spot("Remplissage_Froid_Centre", new Vector3(0f, 40f, -6f), new Vector3(0f, 0f, 6f), 95f, 0.9f, cold, false);
    }

    /// <summary>Lanterne murale sur le mur d'enceinte (trouvé par un rayon depuis l'intérieur), vers 4,5 m de haut.</summary>
    static bool WallLantern(Vector3 from, Vector3 dir, Transform g)
    {
        Physics.SyncTransforms();
        Vector3 o = from + Vector3.up * 4.5f;
        if (!Physics.Raycast(o, dir, out RaycastHit hit, 60f, ArenaLightMask, QueryTriggerInteraction.Ignore)) return false;
        if (hit.distance < 25f) { Debug.Log("[Ambiance] lantern skipped (obstacle " + hit.collider.name + ")"); return false; }
        var w = Spawn(P + "Lanterne_Murale", hit.point - dir * 0.05f, 0f, g);
        if (!w) return false;
        Face(w, w.transform.position, -dir);
        var b = Bounds(w);
        // le dos de la lanterne contre le mur
        float back = Vector3.Dot(b.center - hit.point, dir) + Vector3.Dot(b.extents, new Vector3(Mathf.Abs(dir.x), Mathf.Abs(dir.y), Mathf.Abs(dir.z)));
        w.transform.position -= dir * back;
        foreach (var lt in w.GetComponentsInChildren<Light>(true))
        {
            lt.intensity = 1.5f; lt.range = 12f; lt.shadows = LightShadows.None; lt.cullingMask = ArenaLightMask;
        }
        var halo = AssetDatabase.LoadAssetAtPath<GameObject>(FX + "FX_Halo.prefab");
        if (halo)
            foreach (var lt in w.GetComponentsInChildren<Light>(true))
            {
                var h = (GameObject)PrefabUtility.InstantiatePrefab(halo, w.transform);
                h.transform.position = lt.transform.position;
                h.transform.localScale = Vector3.one * 1.1f;
            }
        return true;
    }

    static bool Lamp(Vector3 p, Transform g, bool colliders)
    {
        var l = TryPlace(P + "Reverbere_Gaz", p, 0f, g, 0.5f);
        if (!l) return false;
        if (!colliders) foreach (var c in l.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var lt in l.GetComponentsInChildren<Light>(true)) { lt.intensity = 2.3f; lt.range = 13f; lt.shadows = LightShadows.None; lt.cullingMask = ArenaLightMask; }
        return true;
    }

    static void Spot(string name, Vector3 from, Vector3 to, float angle, float intensity, Color c, bool shadows)
    {
        var s = new GameObject(name).AddComponent<Light>();
        s.transform.SetParent(root, false);
        s.type = LightType.Spot;
        s.color = c;
        s.spotAngle = angle;
        s.innerSpotAngle = angle * 0.15f;   // bord très doux
        s.intensity = intensity;
        s.range = Vector3.Distance(from, to) * 1.5f;
        s.shadows = shadows ? LightShadows.Soft : LightShadows.None;
        s.renderMode = shadows ? LightRenderMode.ForcePixel : LightRenderMode.Auto;
        s.cullingMask = ArenaLightMask;
        s.transform.position = from;
        s.transform.rotation = Quaternion.LookRotation(to - from);
    }

    static void LightShafts()
    {
        // Seen from the spawn, a cold light pours through the chapel gate onto the boss (back-light).
        // (plus doux et visé plus haut : il dessinait une grosse tache blanche sur les pavés devant le boss)
        Shaft("Contre_Jour_Chapelle", new Vector3(0f, 14f, 47f), new Vector3(0f, 6f, 12f), 40f, 1.3f, 5f, 34f, false);
        // A moonbeam falling between the clouds on the east gallery side.
        Shaft("Rayon_Lune_Est", new Vector3(20f, 34f, 22f), new Vector3(12f, 0f, 4f), 40f, 1.0f, 4.5f, 30f, false);

        var dust = AssetDatabase.LoadAssetAtPath<GameObject>(FX + "FX_Poussiere_Lumineuse.prefab");
        if (dust)
        {
            var d1 = (GameObject)PrefabUtility.InstantiatePrefab(dust, root);
            d1.transform.position = new Vector3(0f, 3.5f, 20f);
            var d2 = (GameObject)PrefabUtility.InstantiatePrefab(dust, root);
            d2.transform.position = new Vector3(13f, 4f, 8f);
        }
    }

    // beam = false : la lumière seule, sans le faisceau visible (ses plans translucides coupaient le chevalier géant en diagonale)
    static void Shaft(string name, Vector3 from, Vector3 to, float spotAngle, float intensity, float beamWidth, float beamLength, bool beam = true)
    {
        var spot = new GameObject(name).AddComponent<Light>();
        spot.transform.SetParent(root, false);
        spot.type = LightType.Spot;
        spot.color = new Color(0.6f, 0.74f, 1f);
        spot.range = Vector3.Distance(from, to) * 1.6f;
        spot.spotAngle = spotAngle;
        spot.intensity = intensity;
        spot.shadows = LightShadows.Soft;
        spot.transform.position = from;
        spot.transform.rotation = Quaternion.LookRotation(to - from);

        var ray = AssetDatabase.LoadAssetAtPath<GameObject>(FX + "FX_Rayon_Lumiere.prefab");
        if (!ray || !beam) return;
        var r = (GameObject)PrefabUtility.InstantiatePrefab(ray, root);
        r.name = name + "_Faisceau";
        r.transform.position = from + (to - from).normalized * 1.5f;
        r.transform.rotation = Quaternion.FromToRotation(Vector3.down, (to - from).normalized);
        r.transform.localScale = new Vector3(beamWidth, beamLength, beamWidth);
    }

    // ================================================================ rain

    static void Rain()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FX + "FX_Pluie.prefab");
        if (!prefab) return;
        var rain = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
        rain.transform.position = new Vector3(0f, 12f, -38f);
        var ps = rain.GetComponent<ParticleSystem>();
        // Light drizzle: a thin, sparse rain that adds mood without hiding the arena or the boss.
        var main = ps.main;
        main.playOnAwake = true; // the pack prefab was saved with play on awake off
        main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.013f);
        var em = ps.emission;
        em.rateOverTimeMultiplier *= 0.3f;
        var pr = rain.GetComponent<ParticleSystemRenderer>();
        pr.lengthScale = 4f; pr.velocityScale = 0.04f;
        main.startColor = new Color(0.8f, 0.88f, 1f, 0.3f);
        var drop = Paris1890FX.Mat("Goutte");
        if (drop) { drop.SetColor("_Color", new Color(0.9f, 1f, 1.2f, 0.25f)); EditorUtility.SetDirty(drop); }
        var col = ps.collision;
        // Low quality: drops collide through a voxel cache (cheap with ~8000 drops). Not on the player or the sword.
        col.quality = ParticleSystemCollisionQuality.Low;
        col.collidesWith = ~((1 << 2) | (1 << 8));
        // Splashes slightly above the hit point so the ground tiles (2 cm over the physical floor) don't hide them.
        foreach (var sub in rain.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (sub == ps) continue;
            var sh = sub.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.0001f;
            sh.position = new Vector3(0f, 0.06f, 0f);
        }
    }

    // ================================================================ reflections

    static void Reflections()
    {
        var probe = new GameObject("Reflets_Arene").AddComponent<ReflectionProbe>();
        probe.transform.SetParent(root, false);
        probe.transform.position = new Vector3(0f, 1.5f, 0f);
        probe.mode = ReflectionProbeMode.Realtime;
        probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
        probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.IndividualFaces;
        probe.resolution = 256;
        probe.boxProjection = true;
        probe.size = new Vector3(118f, 40f, 118f);
        probe.center = new Vector3(0f, 12f, 0f);
        probe.farClipPlane = 200f;
        probe.backgroundColor = Fog;
        probe.clearFlags = ReflectionProbeClearFlags.SolidColor;
    }

    // ================================================================ post-processing (Post Processing v2, Built-in)

    static void PostProcess(Camera cam, Camera vm)
    {
        string path = "Assets/Paris1890/PostProcess_Arene.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<PostProcessProfile>();
        AssetDatabase.CreateAsset(profile, path);

        var bloom = Add<Bloom>(profile);
        bloom.intensity.Override(1.4f);
        bloom.threshold.Override(1.25f);
        bloom.softKnee.Override(0.6f);
        bloom.diffusion.Override(8f);
        bloom.color.Override(new Color(1f, 0.92f, 0.85f));

        var grading = Add<ColorGrading>(profile);
        grading.gradingMode.Override(GradingMode.HighDefinitionRange);
        grading.tonemapper.Override(Tonemapper.ACES);
        grading.postExposure.Override(1.7f);
        grading.saturation.Override(-14f);
        grading.contrast.Override(12f);
        grading.temperature.Override(-6f);

        var vignette = Add<Vignette>(profile);
        vignette.intensity.Override(0.38f);
        vignette.smoothness.Override(0.45f);

        var ao = Add<AmbientOcclusion>(profile);
        ao.mode.Override(AmbientOcclusionMode.MultiScaleVolumetricObscurance);
        ao.intensity.Override(0.45f);

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var vol = new GameObject("PostProcess_Global");
        vol.transform.SetParent(root, false);
        var v = vol.AddComponent<PostProcessVolume>();
        v.isGlobal = true;
        v.priority = 1f;
        v.sharedProfile = profile;

        // On the world camera only: the sword view model is drawn on top afterwards by its own camera.
        var res = AssetDatabase.LoadAssetAtPath<PostProcessResources>("Packages/com.unity.postprocessing/PostProcessing/PostProcessResources.asset");
        var layer = cam.gameObject.AddComponent<PostProcessLayer>();
        layer.Init(res);
        layer.volumeTrigger = cam.transform;
        layer.volumeLayer = 1 << 0;
        layer.antialiasingMode = PostProcessLayer.Antialiasing.SubpixelMorphologicalAntialiasing;
        cam.allowHDR = true;
    }

    static T Add<T>(PostProcessProfile p) where T : PostProcessEffectSettings
    {
        var s = p.AddSettings<T>();
        s.enabled.Override(true);
        s.name = typeof(T).Name;
        s.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(s, p);
        return s;
    }

    // ================================================================ helpers

    static Transform Group(string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root, false);
        return t;
    }

    static GameObject Spawn(string path, Vector3 pos, float yaw, Transform parent)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path + (path.EndsWith(".prefab") ? "" : ".prefab"));
        if (!prefab) { Debug.LogWarning("[Ambiance] missing " + path); return null; }
        var g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        g.transform.position = pos;
        g.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        return g;
    }

    static Bounds Bounds(GameObject g)
    {
        bool any = false;
        var b = new Bounds(g.transform.position, Vector3.zero);
        foreach (var r in g.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r.gameObject.name == "Halo") continue;
            if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
        }
        return b;
    }
}
