using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Generates the arena scene (a ruined cemetery built with the NecroPOLY kit around the gameplay
/// blocks), the player, the boss and the managers, then optionally builds the Windows player.
/// Menu: Purificateur > Rebuild Arena Scene / Build Windows.
/// Command line: -executeMethod ArenaBuilder.BuildAll
/// </summary>
public static class ArenaBuilder
{
    const string ScenePath = "Assets/Scenes/Arena.unity";
    const string MatDir = "Assets/Materials";
    const string Kit = "Assets/EmaceArt/NecroPOLY Dark Corners/Prefabs/";
    const string PalettePath = "Assets/EmaceArt/NecroPOLY Dark Corners/Textures/T_colorPalette2048_CGT.png";
    const string SwordPrefab = "Assets/Danvil/Rusty Sword/Prefabs/RustySword.prefab";
    const string ShovelPrefab = "Assets/Gruno Kromer Contents/FREE Hand-Painted WW2 MPL-50 Shovel/Prefabs/WPN_USSR_Shovel_MPL50.prefab";

    static Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static Transform envRoot;
    static System.Random rng;
    static Texture2D palette;

    [MenuItem("Purificateur/Rebuild Arena Scene")]
    public static void BuildScene()
    {
        rng = new System.Random(42);
        Directory.CreateDirectory("Assets/Scenes");
        Directory.CreateDirectory(MatDir);
        AssetTools.ConvertMaterials();
        CreateMaterials();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ------------------------------------------------------------ lighting & atmosphere
        Color fog = new Color(0.13f, 0.15f, 0.17f);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.42f, 0.46f, 0.55f);
        RenderSettings.ambientEquatorColor = new Color(0.27f, 0.28f, 0.3f);
        RenderSettings.ambientGroundColor = new Color(0.1f, 0.1f, 0.1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0105f;
        RenderSettings.fogColor = fog;
        RenderSettings.skybox = null;

        var moon = new GameObject("Lune").AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = new Color(0.7f, 0.77f, 0.95f);
        moon.intensity = 1.0f;
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = 0.75f;
        moon.transform.rotation = Quaternion.Euler(38f, -35f, 0f);

        envRoot = new GameObject("Arene").transform;

        BuildGround();
        BuildPerimeter();
        BuildInterior();
        BuildDecor();

        // ------------------------------------------------------------ managers
        var gmGo = new GameObject("GameManager");
        var gm = gmGo.AddComponent<GameManager>();
        var hud = gmGo.AddComponent<HUD>();
        var fx = gmGo.AddComponent<FXManager>();
        fx.sparkMat = mats["spark"]; fx.emberMat = mats["ember"]; fx.debrisMat = mats["stoneDark"];
        fx.dustMat = mats["dust"]; fx.glintMat = mats["glint"]; fx.glintRedMat = mats["glintRed"]; fx.coreMat = mats["core"];
        gm.hud = hud;
        gm.fx = fx;

        var spawn = new GameObject("PlayerSpawn").transform;
        spawn.position = new Vector3(0f, 0.05f, -38f);
        spawn.rotation = Quaternion.identity;
        gm.playerSpawn = spawn;

        // ------------------------------------------------------------ player
        BuildPlayer(gm, spawn, fog);

        // ------------------------------------------------------------ boss
        var bm = new BossBuilder.Mats
        {
            stone = mats["bossStone"], iron = mats["bossIron"], dark = mats["swordDark"],
            core = mats["core"], eye = mats["eye"], crack = mats["crack"], edge = mats["bladeEdge"],
            weaponModel = AssetDatabase.LoadAssetAtPath<GameObject>(ShovelPrefab),
        };
        gm.boss = BossBuilder.Build(new Vector3(0f, 0f, 16f), 180f, bm);

        // ------------------------------------------------------------ cemetery dressing: detailed visuals in place of the cubes (colliders kept)
        ArenaDresser.Dress(envRoot);

        // ------------------------------------------------------------ rainy night, Paris 1890 pack (visual only)
        var playerCam = gm.playerCombat.cam;
        ArenaAmbiance.Apply(envRoot, playerCam, playerCam.transform.Find("ViewModelCamera").GetComponent<Camera>());

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[ArenaBuilder] Scene built: " + ScenePath);
    }

    [MenuItem("Purificateur/Build Windows")]
    public static void BuildWindows()
    {
        PlayerSettings.companyName = "Okapi";
        PlayerSettings.productName = "Purificateur";
        PlayerSettings.colorSpace = ColorSpace.Linear;
        PlayerSettings.fullScreenMode = FullScreenMode.FullScreenWindow;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;
        PlayerSettings.visibleInBackground = true;

        string outDir = System.Environment.GetEnvironmentVariable("PURIF_BUILD_DIR");
        if (string.IsNullOrEmpty(outDir))
            outDir = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory), "Purificateur_Prototype");
        Directory.CreateDirectory(outDir);
        var opts = new BuildPlayerOptions
        {
            scenes = new[] { ScenePath },
            locationPathName = Path.Combine(outDir, "Purificateur.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("[ArenaBuilder] Build result: " + report.summary.result + " -> " + opts.locationPathName + " (" + report.summary.totalSize / (1024 * 1024) + " MB)");
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded && Application.isBatchMode)
            EditorApplication.Exit(1);
    }

    public static void BuildAll()
    {
        BuildScene();
        BuildWindows();
    }

    // ================================================================ materials

    static void CreateMaterials()
    {
        mats.Clear();
        palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
        var grey = Shader.Find("Purificateur/Greybox");
        var unlit = Shader.Find("Unlit/Color");
        var std = Shader.Find("Standard");

        // Environment: flat colours picked in the NecroPOLY palette so the gameplay blocks match the kit.
        Pal("ground", 30, 800);
        Pal("stone", 95, 575);
        Pal("stoneLight", 95, 500);
        Pal("stoneDark", 95, 760);
        Pal("moss", 150, 650);
        Pal("wood", 395, 650);
        Pal("zinc", 218, 25, 0.25f);
        Pal("iron", 24, 75, 0.3f);
        Pal("roofRed", 316, 125);
        Pal("window", 24, 75, 0.4f);

        // Boss stays a cube colossus (greybox look).
        Grey("bossStone", grey, new Color(0.5f, 0.47f, 0.43f), 0.12f, 0.08f);
        Grey("bossIron", grey, new Color(0.19f, 0.19f, 0.22f), 0.12f, 0.35f, 0.4f);
        Unlit("windowLit", unlit, new Color(0.95f, 0.62f, 0.28f));
        Unlit("lamp", unlit, new Color(1f, 0.8f, 0.5f));
        Unlit("core", unlit, new Color(1f, 0.5f, 0.12f));
        Unlit("eye", unlit, new Color(1f, 0.42f, 0.1f));
        Unlit("crack", unlit, new Color(1f, 0.38f, 0.08f));
        Unlit("spark", unlit, new Color(1f, 0.93f, 0.68f));
        Unlit("ember", unlit, new Color(1f, 0.5f, 0.15f));
        Unlit("glint", unlit, new Color(1f, 1f, 1f));
        Unlit("glintRed", unlit, new Color(1f, 0.12f, 0.08f));
        Unlit("bladeEdge", unlit, new Color(0.75f, 0.72f, 0.66f));
        Unlit("swordEdge", unlit, new Color(0.6f, 0.92f, 1f));
        Unlit("vial", unlit, new Color(1f, 0.6f, 0.2f));
        Std("dust", std, new Color(0.42f, 0.41f, 0.4f), 0f, 0f);
        Std("swordSteel", std, new Color(0.78f, 0.8f, 0.84f), 0.85f, 0.75f);
        Std("swordDark", std, new Color(0.1f, 0.1f, 0.11f), 0.2f, 0.3f);
    }

    /// <summary>Standard material that samples a single pixel of the kit palette (UV scale 0).</summary>
    static void Pal(string name, float px, float py, float smooth = 0.05f)
    {
        var m = LoadOrCreate(name, Shader.Find("Standard"));
        m.SetTexture("_MainTex", palette);
        m.SetTextureScale("_MainTex", Vector2.zero);
        m.SetTextureOffset("_MainTex", new Vector2(px / 486f, 1f - py / 1217f));
        m.SetColor("_Color", Color.white);
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Metallic", 0f);
        mats[name] = m;
    }

    static void Grey(string name, Shader s, Color c, float lineAlpha, float smooth, float metal = 0f)
    {
        var m = LoadOrCreate(name, s);
        m.SetColor("_Color", c);
        m.SetColor("_LineColor", new Color(0f, 0f, 0f, lineAlpha));
        m.SetFloat("_Glossiness", smooth);
        m.SetFloat("_Metallic", metal);
        mats[name] = m;
    }

    static void Unlit(string name, Shader s, Color c)
    {
        var m = LoadOrCreate(name, s);
        m.SetColor("_Color", c);
        mats[name] = m;
    }

    static void Std(string name, Shader s, Color c, float metal, float smooth)
    {
        var m = LoadOrCreate(name, s);
        m.SetColor("_Color", c);
        m.SetFloat("_Metallic", metal);
        m.SetFloat("_Glossiness", smooth);
        mats[name] = m;
    }

    static Material LoadOrCreate(string name, Shader s)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m)
        {
            m = new Material(s);
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = s;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ================================================================ geometry helpers

    static GameObject Box(string name, Vector3 center, Vector3 size, string mat, float yaw = 0f, bool collider = true, Transform parent = null)
    {
        return BoxRot(name, center, size, mat, Quaternion.Euler(0f, yaw, 0f), collider, parent);
    }

    static GameObject BoxRot(string name, Vector3 center, Vector3 size, string mat, Quaternion rot, bool collider = true, Transform parent = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent ? parent : envRoot, false);
        go.transform.position = center;
        go.transform.rotation = rot;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mats[mat];
        if (!collider) Object.DestroyImmediate(go.GetComponent<BoxCollider>());
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        return go;
    }

    /// <summary>A box from one point to another (beams, bridges, ramps).</summary>
    static GameObject Beam(string name, Vector3 a, Vector3 b, float width, float thickness, string mat, Transform parent = null)
    {
        Vector3 d = b - a;
        var rot = Quaternion.LookRotation(d.normalized, Vector3.up);
        return BoxRot(name, (a + b) * 0.5f, new Vector3(width, thickness, d.magnitude), mat, rot, true, parent);
    }

    /// <summary>A crypt wall: body + a slightly wider cap stone + a darker plinth.</summary>
    static void CryptWall(string name, Vector3 center, Vector3 size, float yaw, Transform parent)
    {
        Box(name, center, size, "stone", yaw, true, parent);
        float top = center.y + size.y / 2f;
        float bottom = center.y - size.y / 2f;
        var capSize = new Vector3(size.x + (size.x < size.z ? 0.3f : 0.2f), 0.3f, size.z + (size.z < size.x ? 0.3f : 0.2f));
        Box(name + "_Chaperon", new Vector3(center.x, top + 0.15f, center.z), capSize, "stoneDark", yaw, true, parent);
        var plinth = new Vector3(size.x + (size.x < size.z ? 0.16f : 0.05f), 0.5f, size.z + (size.z < size.x ? 0.16f : 0.05f));
        Box(name + "_Socle", new Vector3(center.x, bottom + 0.25f, center.z), plinth, "moss", yaw, false, parent);
    }

    /// <summary>A square pillar with base and capital (obelisk-like cemetery post).</summary>
    static void Pillar(string name, Vector3 foot, float width, float height, string mat, Transform parent)
    {
        Box(name, foot + Vector3.up * height / 2f, new Vector3(width, height, width), mat, 0f, true, parent);
        Box(name + "_Base", foot + Vector3.up * 0.3f, new Vector3(width + 0.4f, 0.6f, width + 0.4f), "moss", 0f, true, parent);
        Box(name + "_Chapiteau", foot + Vector3.up * (height + 0.2f), new Vector3(width + 0.5f, 0.4f, width + 0.5f), "stoneDark", 0f, true, parent);
    }

    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static Transform Group(string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(envRoot, false);
        return t;
    }

    // ================================================================ NecroPOLY kit placement

    /// <summary>
    /// Instantiates a kit prefab (linked to the asset). Its lights are tamed for the Built-in pipeline
    /// (the kit ships URP intensities around 100) and colliders can be stripped for pure decoration.
    /// </summary>
    static GameObject Place(string rel, Vector3 pos, float yaw, float scale = 1f, Transform parent = null, bool colliders = true, int keepLights = 1)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Kit + rel + ".prefab");
        if (!prefab) { Debug.LogWarning("[ArenaBuilder] missing kit prefab " + rel); return null; }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent ? parent : envRoot);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = prefab.transform.localScale * scale;
        TameLights(go, keepLights);
        if (!colliders) foreach (var c in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        return go;
    }

    static void TameLights(GameObject go, int keep)
    {
        int kept = 0;
        foreach (var l in go.GetComponentsInChildren<Light>(true))
        {
            if (kept >= keep) { l.enabled = false; continue; }
            kept++;
            l.intensity = 1.5f;
            l.range = Mathf.Min(l.range, 12f);
            l.shadows = LightShadows.None;
            l.color = new Color(1f, 0.62f, 0.32f);
            l.renderMode = LightRenderMode.Auto;
        }
    }

    /// <summary>Places a kit piece so its renderer bounds are centered on (x, z) with the bottom at y (or the top at y).</summary>
    static GameObject PlaceBounds(string rel, Vector3 at, float yaw, float scale, Transform parent, bool colliders, bool alignTop = false, int keepLights = 0)
    {
        var go = Place(rel, Vector3.zero, yaw, scale, parent, colliders, keepLights);
        if (!go) return null;
        var b = AssetTools.BoundsOf(go);
        Vector3 offset = new Vector3(at.x - b.center.x, (alignTop ? at.y - b.max.y : at.y - b.min.y), at.z - b.center.z);
        go.transform.position += offset;
        return go;
    }

    // ================================================================ arena

    static void BuildGround()
    {
        var g = Group("Sol");
        // Physical floor (flat, reliable for the controller and the boss feet).
        Box("Sol", new Vector3(0f, -0.5f, 0f), new Vector3(140f, 1f, 140f), "ground", 0f, true, g);
        // Visual: NecroPOLY flagstone ground tiles (19 x 30 m), top flush with y = 0.
        for (int ix = 0; ix < 8; ix++)
            for (int iz = 0; iz < 5; iz++)
            {
                Vector3 c = new Vector3(-66.5f + ix * 19f, 0.02f, -60f + iz * 30f);
                PlaceBounds("Assets/Ground/necroPOLY_Ground_PRE", c, 0f, 1f, g, false, true);
            }
        // Cobbled alley from the spawn to the boss, and a cross alley.
        var road = Group("Allees");
        for (float z = -44f; z < 34f; z += 10.5f)
            PlaceBounds("Assets/Roads/EA01_Env_Road_Cobble_01b_PRE", new Vector3(0f, 0.06f, z), 0f, 1f, road, false, true);
        for (float x = -38f; x < 40f; x += 10.5f)
            if (Mathf.Abs(x) > 5f) PlaceBounds("Assets/Roads/EA01_Env_Road_Cobble_01b_PRE", new Vector3(x, 0.06f, -9f), 90f, 1f, road, false, true);
    }

    static void BuildPerimeter()
    {
        var g = Group("Enceinte");
        // Cemetery enclosure wall (5 m) with pillars, a rusty fence on top and lanterns.
        const float edge = 45f;
        for (int side = 0; side < 4; side++)
        {
            bool alongX = side < 2;
            float sign = side % 2 == 0 ? 1f : -1f;
            for (float a = -edge; a < edge; a += 9f)
            {
                float mid = a + 4.5f;
                Vector3 c = alongX ? new Vector3(mid, 2.5f, sign * edge) : new Vector3(sign * edge, 2.5f, mid);
                Vector3 size = alongX ? new Vector3(9f, 5f, 1.2f) : new Vector3(1.2f, 5f, 9f);
                CryptWall("Enceinte_" + side, c, size, 0f, g);
                Vector3 post = alongX ? new Vector3(a, 0f, sign * edge) : new Vector3(sign * edge, 0f, a);
                Pillar("Enceinte_Pilier", post, 1.8f, 6.2f, "stoneDark", g);
                // Fence bars on top of the wall.
                for (int b = 1; b < 9; b++)
                {
                    Vector3 bp = alongX ? new Vector3(a + b, 5.9f, sign * edge) : new Vector3(sign * edge, 5.9f, a + b);
                    Box("Grille", bp, new Vector3(0.08f, 1.5f, 0.08f), "iron", 0f, false, g);
                }
                Vector3 rail = alongX ? new Vector3(mid, 6.55f, sign * edge) : new Vector3(sign * edge, 6.55f, mid);
                Box("Grille_Rail", rail, alongX ? new Vector3(9f, 0.08f, 0.08f) : new Vector3(0.08f, 0.08f, 9f), "iron", 0f, false, g);
            }
        }
        // Invisible boundary so nobody climbs out of the cemetery.
        var inv = Group("Limites");
        for (int i = 0; i < 4; i++)
        {
            bool alongX = i < 2;
            float sign = i % 2 == 0 ? 1f : -1f;
            var b = Box("Limite_" + i, alongX ? new Vector3(0f, 40f, sign * 46.4f) : new Vector3(sign * 46.4f, 40f, 0f),
                alongX ? new Vector3(100f, 80f, 1f) : new Vector3(1f, 80f, 100f), "stone", 0f, true, inv);
            Object.DestroyImmediate(b.GetComponent<MeshRenderer>());
            Object.DestroyImmediate(b.GetComponent<MeshFilter>());
        }

        // Backdrop: whole NecroPOLY cemetery chunks beyond the wall (visual only, lights off).
        var back = Group("Cimetiere_Lointain");
        PlaceBounds("NecroPOLY Chunks/EA_Bld_Tomb_Niche_Clean_Class_A_01c_PRE", new Vector3(0f, -0.4f, 47f + 53f), 180f, 1f, back, false);
        PlaceBounds("NecroPOLY Chunks/NecroPOLY_Chunk_01b_PRE", new Vector3(0f, -0.4f, -47f - 48f), 0f, 1f, back, false);
        PlaceBounds("NecroPOLY Chunks/NecroPOLY_Chunk_01a_PRE", new Vector3(-47f - 51f, -0.4f, 0f), 90f, 1f, back, false);
        PlaceBounds("NecroPOLY Chunks/NecroPOLY_Chunk_01d_PRE", new Vector3(47f + 46f, -0.4f, 0f), 90f, 1f, back, false);
    }

    static void BuildInterior()
    {
        // ---------------------------------------------------------- spawn plaza (south)
        var south = Group("Place_Sud");
        // Overturned hearse.
        BoxRot("Corbillard", new Vector3(-8f, 1.1f, -30f), new Vector3(4.6f, 2.2f, 2.2f), "wood", Quaternion.Euler(0f, 20f, 80f), true, south);
        BoxRot("Roue_1", new Vector3(-6.6f, 1.2f, -28.8f), new Vector3(0.3f, 1.6f, 1.6f), "iron", Quaternion.Euler(0f, 20f, 45f), true, south);
        BoxRot("Roue_2", new Vector3(-9.6f, 0.5f, -31f), new Vector3(0.3f, 1.6f, 1.6f), "iron", Quaternion.Euler(10f, 50f, 15f), true, south);
        // Low barricade to slide under (beam at 1.2 m to 1.7 m).
        Box("Barricade_PoteauG", new Vector3(-3.2f, 0.85f, -27f), new Vector3(0.5f, 1.7f, 0.5f), "wood", 0f, true, south);
        Box("Barricade_PoteauD", new Vector3(3.2f, 0.85f, -27f), new Vector3(0.5f, 1.7f, 0.5f), "wood", 0f, true, south);
        Box("Barricade_Poutre", new Vector3(0f, 1.45f, -27f), new Vector3(6.9f, 0.5f, 0.5f), "wood", 0f, true, south);
        // Coffins.
        Box("Cercueil_1", new Vector3(9f, 0.45f, -33f), new Vector3(1f, 0.9f, 2.2f), "wood", 15f, true, south);
        Box("Cercueil_2", new Vector3(10.6f, 0.45f, -32.3f), new Vector3(1f, 0.9f, 2.2f), "wood", -10f, true, south);
        Box("Cercueil_3", new Vector3(9.8f, 1.35f, -32.6f), new Vector3(1f, 0.9f, 2.2f), "wood", 40f, true, south);

        // ---------------------------------------------------------- wallrun walls (crypt walls)
        var walls = Group("Murs_Wallrun");
        CryptWall("Mur_W1", new Vector3(-13f, 3f, -18f), new Vector3(0.6f, 6f, 14f), 0f, walls);
        CryptWall("Mur_W2", new Vector3(13f, 3f, -18f), new Vector3(0.6f, 6f, 14f), 0f, walls);
        CryptWall("Mur_W3", new Vector3(-7f, 2.75f, -6f), new Vector3(12f, 5.5f, 0.6f), 25f, walls);
        CryptWall("Mur_W4", new Vector3(8f, 2.75f, -4f), new Vector3(12f, 5.5f, 0.6f), -25f, walls);
        CryptWall("Mur_W5", new Vector3(-30f, 3.5f, 22f), new Vector3(0.6f, 7f, 16f), 0f, walls);
        CryptWall("Mur_W6", new Vector3(32f, 3.5f, -24f), new Vector3(0.6f, 7f, 16f), 0f, walls);
        CryptWall("Mur_W7", new Vector3(-21f, 3f, 25f), new Vector3(10f, 6f, 0.6f), -15f, walls);
        // Broken wall with a hole (wallrun + slide through).
        Box("Mur_Casse_Bas_G", new Vector3(16f, 1.5f, 24f), new Vector3(5f, 3f, 0.6f), "stone", 10f, true, walls);
        Box("Mur_Casse_Haut", new Vector3(19.4f, 4.5f, 24.6f), new Vector3(12f, 3f, 0.6f), "stone", 10f, true, walls);
        Box("Mur_Casse_Bas_D", new Vector3(23f, 1.5f, 25.2f), new Vector3(4f, 3f, 0.6f), "stone", 10f, true, walls);
        // Burial niches on the long walls (dark recesses, decoration only).
        foreach (var wx in new[] { -13f, 13f })
            for (int i = 0; i < 4; i++)
                for (int j = 0; j < 2; j++)
                {
                    float side = wx < 0 ? 1f : -1f;
                    Box("Niche", new Vector3(wx + side * 0.31f, 1.6f + j * 2f, -23.25f + i * 3.5f), new Vector3(0.04f, 1.3f, 2.2f), "window", 0f, false, walls);
                }

        // ---------------------------------------------------------- central monument (old fountain)
        var monument = Group("Monument");
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Vector3 p = new Vector3(Mathf.Sin(a) * 6f, 0.45f, 4f + Mathf.Cos(a) * 6f);
            Box("Bassin_" + i, p, new Vector3(4.9f, 0.9f, 0.8f), "stoneDark", a * Mathf.Rad2Deg + 90f, true, monument);
        }
        Box("Socle", new Vector3(0f, 1.25f, 4f), new Vector3(2.2f, 2.5f, 2.2f), "stone", 0f, true, monument);
        Box("Socle_Corniche", new Vector3(0f, 2.6f, 4f), new Vector3(2.6f, 0.3f, 2.6f), "stoneDark", 0f, true, monument);
        BoxRot("Ange_Brise_1", new Vector3(0.3f, 3.4f, 4.2f), new Vector3(1.0f, 1.4f, 0.8f), "stoneLight", Quaternion.Euler(10f, 30f, 25f), true, monument);
        BoxRot("Ange_Brise_Aile", new Vector3(-3.2f, 0.4f, 1.6f), new Vector3(1.6f, 0.8f, 0.3f), "stoneLight", Quaternion.Euler(0f, 60f, 10f), true, monument);

        // ---------------------------------------------------------- west: mausoleum + bell tower + bridge
        var west = Group("Mausolee_Ouest");
        Vector3 hc = new Vector3(-26f, 0f, 0f);
        float hh = 6f;
        Box("Mausolee_Mur_N", hc + new Vector3(0f, hh / 2f, 4.5f), new Vector3(9.6f, hh, 0.6f), "stone", 0f, true, west);
        Box("Mausolee_Mur_O", hc + new Vector3(-4.5f, hh / 2f, 0f), new Vector3(0.6f, hh, 9f), "stone", 0f, true, west);
        Box("Mausolee_Mur_S_G", hc + new Vector3(-3f, hh / 2f, -4.5f), new Vector3(3.6f, hh, 0.6f), "stone", 0f, true, west);
        Box("Mausolee_Mur_S_D", hc + new Vector3(3f, hh / 2f, -4.5f), new Vector3(3.6f, hh, 0.6f), "stone", 0f, true, west);
        Box("Mausolee_Linteau_S", hc + new Vector3(0f, 5f, -4.5f), new Vector3(2.4f, 2f, 0.6f), "stone", 0f, true, west);
        Box("Mausolee_Fronton", hc + new Vector3(0f, 6.6f, -4.6f), new Vector3(4.5f, 1.2f, 0.5f), "stoneDark", 0f, false, west);
        Box("Mausolee_Fronton_2", hc + new Vector3(0f, 7.4f, -4.6f), new Vector3(2.4f, 0.6f, 0.5f), "stoneDark", 0f, false, west);
        Box("Mausolee_Mur_E_Bas", hc + new Vector3(4.5f, 1.25f, 0f), new Vector3(0.6f, 2.5f, 9f), "stone", 0f, true, west);
        Box("Mausolee_Mur_E_Haut", hc + new Vector3(4.5f, 5.25f, 0f), new Vector3(0.6f, 1.5f, 9f), "stone", 0f, true, west);
        Box("Mausolee_Mur_E_Pilier", hc + new Vector3(4.5f, 3.5f, 0f), new Vector3(0.6f, 2f, 1.5f), "stone", 0f, true, west);
        Box("Mausolee_Toit", hc + new Vector3(0f, hh + 0.15f, 2.25f), new Vector3(9.6f, 0.3f, 4.8f), "zinc", 0f, true, west);
        Box("Cercueil_M1", new Vector3(-19.2f, 0.45f, 4.2f), new Vector3(1f, 0.9f, 2.2f), "wood", 10f, true, west);
        Box("Cercueil_M2", new Vector3(-20.4f, 1.3f, 2.5f), new Vector3(1.4f, 2.6f, 1.4f), "stoneDark", 0f, true, west);
        Box("Clocher_Ouest", new Vector3(-26f, 6f, 6.25f), new Vector3(3.5f, 12f, 3.5f), "stoneDark", 0f, true, west);
        Box("Clocher_Toit", new Vector3(-26f, 12.4f, 6.25f), new Vector3(4.1f, 0.8f, 4.1f), "roofRed", 0f, true, west);
        Pillar("Colonne_Haute", new Vector3(-14f, 0f, 14f), 2.5f, 11.6f, "stoneDark", west);
        Beam("Passerelle", new Vector3(-26f, 11.85f, 6.25f), new Vector3(-14f, 11.85f, 14f), 1.3f, 0.3f, "wood", west);

        // ---------------------------------------------------------- east: crypt arcade walkway + high tower
        var east = Group("Galerie_Est");
        float ax = 24f;
        float[] pz = { -6f, 2f, 10f, 18f };
        foreach (float z in pz) Box("Galerie_Pilier", new Vector3(ax, 4.5f, z), new Vector3(2f, 9f, 2f), "stone", 0f, true, east);
        Box("Galerie_Tablier", new Vector3(ax, 9.5f, 6f), new Vector3(2.6f, 1f, 26f), "stoneDark", 0f, true, east);
        for (int i = 0; i < 3; i++)
            Box("Galerie_Arche", new Vector3(ax, 8.4f, -2f + i * 8f), new Vector3(2f, 1.2f, 6f), "stone", 0f, true, east);
        Box("Eboulis_1", new Vector3(ax, 1f, -12f), new Vector3(2.4f, 2f, 1.8f), "stoneDark", 0f, true, east);
        Box("Eboulis_2", new Vector3(ax, 2f, -10f), new Vector3(2.4f, 4f, 1.8f), "stoneDark", 0f, true, east);
        Box("Eboulis_3", new Vector3(ax, 3.25f, -8f), new Vector3(2.4f, 6.5f, 1.8f), "stoneDark", 0f, true, east);
        Box("Tour_Est", new Vector3(ax, 7.5f, 21.5f), new Vector3(3f, 15f, 3f), "stoneDark", 0f, true, east);
        Box("Tour_Est_Toit", new Vector3(ax, 15.3f, 21.5f), new Vector3(3.6f, 0.6f, 3.6f), "roofRed", 0f, true, east);

        // ---------------------------------------------------------- north: chapel ruin facade with gallery
        var north = Group("Chapelle_Nord");
        Box("Chapelle_Mur_G", new Vector3(-10f, 7f, 34f), new Vector3(12f, 14f, 1.5f), "stone", 0f, true, north);
        Box("Chapelle_Mur_D", new Vector3(10f, 7f, 34f), new Vector3(12f, 14f, 1.5f), "stone", 0f, true, north);
        Box("Chapelle_Linteau", new Vector3(0f, 10.5f, 34f), new Vector3(8f, 7f, 1.5f), "stone", 0f, true, north);
        Box("Chapelle_Pignon", new Vector3(0f, 15f, 34f), new Vector3(10f, 2f, 1.5f), "stoneDark", 0f, false, north);
        Box("Chapelle_Croix_V", new Vector3(0f, 17.5f, 34f), new Vector3(0.5f, 3f, 0.5f), "iron", 0f, false, north);
        Box("Chapelle_Croix_H", new Vector3(0f, 18f, 34f), new Vector3(1.8f, 0.5f, 0.5f), "iron", 0f, false, north);
        Box("Chapelle_Contrefort_G", new Vector3(-17.5f, 8f, 34f), new Vector3(3f, 16f, 3f), "stoneDark", 0f, true, north);
        Box("Chapelle_Contrefort_D", new Vector3(17.5f, 8f, 34f), new Vector3(3f, 16f, 3f), "stoneDark", 0f, true, north);
        Box("Chapelle_Galerie", new Vector3(0f, 7.85f, 32.55f), new Vector3(30f, 0.3f, 1.4f), "stoneDark", 0f, true, north);
        Box("Chapelle_Rosace", new Vector3(0f, 11f, 33.2f), new Vector3(3.2f, 3.2f, 0.1f), "windowLit", 0f, false, north);
        Beam("Colonne_Effondree", new Vector3(-5f, 0.3f, 24f), new Vector3(-11f, 7.9f, 32.4f), 2f, 0.6f, "stone", north);

        // ---------------------------------------------------------- broken columns
        var cols = Group("Colonnes");
        Vector3[] colPos = { new Vector3(-20f, 0f, -12f), new Vector3(-20f, 0f, -22f), new Vector3(20f, 0f, -10f), new Vector3(21f, 0f, -21f), new Vector3(-34f, 0f, -26f), new Vector3(36f, 0f, 30f) };
        float[] colH = { 8f, 5f, 7f, 9.5f, 6f, 8f };
        for (int i = 0; i < colPos.Length; i++)
        {
            Box("Colonne_" + i, colPos[i] + Vector3.up * colH[i] / 2f, new Vector3(2f, colH[i], 2f), "stone", 0f, true, cols);
            Box("Chapiteau_" + i, colPos[i] + Vector3.up * (colH[i] + 0.25f), new Vector3(2.6f, 0.5f, 2.6f), "stoneDark", 0f, true, cols);
            Box("Base_" + i, colPos[i] + Vector3.up * 0.3f, new Vector3(2.5f, 0.6f, 2.5f), "moss", 0f, true, cols);
        }

        // ---------------------------------------------------------- obelisks around the fight zone
        var ring = Group("Obelisques_Arene");
        float[] ringH = { 4f, 6f, 7.5f, 6f, 4.5f };
        for (int i = 0; i < 5; i++)
        {
            float a = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            Vector3 p = new Vector3(Mathf.Sin(a) * 18f, 0f, 8f + Mathf.Cos(a) * 18f);
            Box("Obelisque_" + i, p + Vector3.up * ringH[i] / 2f, new Vector3(2f, ringH[i], 2f), "stone", 0f, true, ring);
            Box("Obelisque_Chapiteau_" + i, p + Vector3.up * (ringH[i] + 0.2f), new Vector3(2.5f, 0.4f, 2.5f), "stoneDark", 0f, true, ring);
        }

        // Pillar staircases: hop from 3.5 m up to 13.5 m to reach the boss head in phase 3.
        var stairs = Group("Escaliers_Piliers");
        Vector3[] stairA = { new Vector3(-10f, 0f, 0f), new Vector3(-12.6f, 0f, 1.5f), new Vector3(-15.2f, 0f, 3f), new Vector3(-17.8f, 0f, 4.5f) };
        Vector3[] stairB = { new Vector3(10f, 0f, 2f), new Vector3(12.6f, 0f, 3.5f), new Vector3(15.2f, 0f, 5f), new Vector3(17.8f, 0f, 6.5f) };
        float[] stairH = { 3.5f, 7f, 10.5f, 13.5f };
        for (int i = 0; i < 4; i++)
        {
            Box("EscalierA_" + i, stairA[i] + Vector3.up * stairH[i] / 2f, new Vector3(2f, stairH[i], 2f), "stoneDark", 0f, true, stairs);
            Box("EscalierB_" + i, stairB[i] + Vector3.up * stairH[i] / 2f, new Vector3(2f, stairH[i], 2f), "stoneDark", 0f, true, stairs);
        }

        // Portico (cemetery gate) between the spawn and the fight: pillars + lintel walkway at 6.8 m.
        var portico = Group("Portail");
        float[] porX = { -9f, -5f, 5f, 9f };
        foreach (float x in porX) Box("Portail_Pilier", new Vector3(x, 3f, -14f), new Vector3(1.4f, 6f, 1.4f), "stone", 0f, true, portico);
        Box("Portail_Linteau", new Vector3(0f, 6.4f, -14f), new Vector3(19.4f, 0.8f, 1.6f), "stoneDark", 0f, true, portico);
        for (int b = 0; b < 7; b++)
            Box("Portail_Grille", new Vector3(-4.2f + b * 0.3f, 1.4f, -14f), new Vector3(0.07f, 2.8f, 0.07f), "iron", 0f, false, portico);
        BoxRot("Portail_Battant", new Vector3(3.3f, 1.4f, -15f), new Vector3(2.4f, 2.8f, 0.08f), "iron", Quaternion.Euler(0f, 70f, 0f), false, portico);

        // Extra ruined walls (cover, wallrun, hiding from the boss).
        var ruins = Group("Ruines");
        CryptWall("Ruine_SO_1", new Vector3(-30f, 2f, -34f), new Vector3(7f, 4f, 0.6f), 0f, ruins);
        CryptWall("Ruine_SO_2", new Vector3(-33.2f, 2.5f, -31f), new Vector3(0.6f, 5f, 6f), 0f, ruins);
        CryptWall("Ruine_SE_1", new Vector3(29f, 2.5f, -36f), new Vector3(8f, 5f, 0.6f), 10f, ruins);
        CryptWall("Ruine_E_1", new Vector3(36f, 3f, -6f), new Vector3(0.6f, 6f, 9f), 0f, ruins);
        CryptWall("Ruine_N_1", new Vector3(-4f, 2.5f, 21f), new Vector3(7f, 5f, 0.6f), 70f, ruins);
        CryptWall("Ruine_N_2", new Vector3(7f, 2f, 31f), new Vector3(8f, 4f, 0.6f), -10f, ruins);
        CryptWall("Ruine_O_1", new Vector3(-21f, 2.5f, 13f), new Vector3(0.6f, 5f, 6f), 0f, ruins);
        CryptWall("Ruine_O_2", new Vector3(-36f, 3f, 16f), new Vector3(0.6f, 6f, 8f), 0f, ruins);
        // Kit ruin arches.
        Place("Assets/Ruins/EA_Arch_Wall04_Ruin_01b_PRE", new Vector3(-27f, 0f, -20f), 30f, 1.2f, ruins);
        Place("Assets/Ruins/EA_Arch_Wall04_Ruin_01b_PRE", new Vector3(28f, 0f, 2f), -70f, 1.2f, ruins);
        Place("Assets/Ruins/EA_Arch_Wall04_Ruin_01b_PRE", new Vector3(-6f, 0f, -36f), 10f, 1.1f, ruins);

        // ---------------------------------------------------------- dead trees (kit)
        var trees = Group("Arbres_Morts");
        Vector3[] treePos = { new Vector3(-16f, 0f, -28f), new Vector3(18f, 0f, -31f), new Vector3(-35f, 0f, -8f), new Vector3(35f, 0f, 6f), new Vector3(-8f, 0f, 17f), new Vector3(11f, 0f, 15f), new Vector3(-36f, 0f, 34f), new Vector3(36f, 0f, -38f) };
        for (int i = 0; i < treePos.Length; i++)
        {
            bool nearBoss = treePos[i].z > 10f && Mathf.Abs(treePos[i].x) < 15f;
            if (nearBoss) Place("Assets/Nature/Trees/EA_Nature_Tree_12d_PRE", treePos[i], R(0f, 360f), 0.85f, trees);
            else Place("Assets/Nature/Trees/EA03_Environment_Nature_Tree_1b_PRE", treePos[i], R(0f, 360f), R(0.38f, 0.48f), trees);
        }
        // Cypresses along the enclosure.
        Vector3[] cypress = { new Vector3(-41f, 0f, -41f), new Vector3(41f, 0f, -41f), new Vector3(-41f, 0f, 41f), new Vector3(41f, 0f, 41f), new Vector3(-41f, 0f, 12f), new Vector3(41f, 0f, -14f), new Vector3(-16f, 0f, 41.5f), new Vector3(18f, 0f, 41.5f) };
        foreach (var c in cypress) Place("Assets/Nature/Trees/EA_Environment_Nature_Tree_3c_PRE", c, R(0f, 360f), R(0.85f, 1.05f), trees);

        // ---------------------------------------------------------- graves
        var graves = Group("Tombes");
        GraveField(graves, new Vector3(-24f, 0f, -38f), 2, 5, 2.8f, 3.2f, 0f);
        GraveField(graves, new Vector3(22f, 0f, -38f), 2, 4, 2.8f, 3.2f, 0f);
        GraveField(graves, new Vector3(-38f, 0f, -18f), 4, 2, 3f, 3.2f, 90f);
        GraveField(graves, new Vector3(36f, 0f, 22f), 3, 2, 3f, 3.2f, 90f);
        GraveField(graves, new Vector3(-12f, 0f, 29f), 2, 3, 3f, 2.8f, 180f);
        GraveField(graves, new Vector3(13f, 0f, 27f), 2, 3, 3f, 2.8f, 180f);
        GraveField(graves, new Vector3(-39f, 0f, 2f), 3, 2, 3f, 3f, 90f);
        GraveField(graves, new Vector3(31f, 0f, -14f), 2, 3, 3f, 3f, 0f);

        // ---------------------------------------------------------- low cover walls
        var cover = Group("Murets");
        for (int i = 0; i < 12; i++)
        {
            Vector3 p = RandomFreePoint(6f);
            Box("Muret_" + i, new Vector3(p.x, 0.65f, p.z), new Vector3(R(3f, 6f), 1.3f, 0.7f), "stoneDark", R(0f, 180f), true, cover);
        }

        // ---------------------------------------------------------- debris
        var debris = Group("Debris");
        for (int i = 0; i < 30; i++)
        {
            Vector3 p = RandomFreePoint(4f);
            float s = R(0.4f, 1.4f);
            BoxRot("Debris_" + i, new Vector3(p.x, s * 0.35f, p.z), new Vector3(s, s * 0.7f, s * R(0.7f, 1.3f)), rng.NextDouble() < 0.5 ? "stone" : "stoneDark",
                Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)), true, debris);
        }

        // ---------------------------------------------------------- lanterns (kit, 10 to 12 m)
        var lamps = Group("Lanternes");
        Vector3[] lampPos = { new Vector3(-10f, 0f, -36f), new Vector3(10f, 0f, -36f), new Vector3(-21f, 0f, -26f), new Vector3(21f, 0f, -26f), new Vector3(-31f, 0f, 9f), new Vector3(31f, 0f, 12f), new Vector3(-9f, 0f, 30f), new Vector3(9f, 0f, 30f) };
        string[] lampKinds = { "EA_Exterior_Lantern_Solid_01a_PRE", "EA_Exterior_Lantern_Solid_01b_PRE", "EA_Exterior_Lantern_Solid_01c_PRE" };
        for (int i = 0; i < lampPos.Length; i++)
            Place("Assets/Props/" + lampKinds[i % 3], lampPos[i], R(0f, 360f), 0.75f, lamps, true, 1);
    }

    /// <summary>Rows of headstones, crosses and slabs (low, the boss strides over them).</summary>
    static void GraveField(Transform parent, Vector3 origin, int rows, int cols, float dx, float dz, float yaw)
    {
        var rot = Quaternion.Euler(0f, yaw, 0f);
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                Vector3 p = origin + rot * new Vector3((c - (cols - 1) / 2f) * dx, 0f, (r - (rows - 1) / 2f) * dz);
                p += new Vector3(R(-0.3f, 0.3f), 0f, R(-0.3f, 0.3f));
                Physics.SyncTransforms();
                if (Physics.CheckBox(p + Vector3.up * 1.2f, new Vector3(1.2f, 1f, 1.6f), rot)) continue;
                float y = yaw + R(-8f, 8f);
                var q = Quaternion.Euler(R(-6f, 6f), y, R(-5f, 5f));
                int kind = rng.Next(4);
                var g = new GameObject("Tombe").transform;
                g.SetParent(parent, false);
                if (kind == 0 || kind == 3)
                {
                    // Headstone with a slab in front.
                    BoxRot("Stele", p + q * new Vector3(0f, 0.75f, 0.9f), new Vector3(0.95f, 1.5f, 0.22f), "stone", q, true, g);
                    BoxRot("Stele_Haut", p + q * new Vector3(0f, 1.55f, 0.9f), new Vector3(0.6f, 0.2f, 0.22f), "stone", q, true, g);
                    BoxRot("Dalle", p + q * new Vector3(0f, 0.18f, -0.2f), new Vector3(1.1f, 0.36f, 2.0f), "stoneDark", q, true, g);
                }
                else if (kind == 1)
                {
                    // Iron or stone cross on a mound.
                    string m = rng.NextDouble() < 0.5 ? "iron" : "stoneLight";
                    BoxRot("Croix_V", p + q * new Vector3(0f, 0.95f, 0.8f), new Vector3(0.16f, 1.9f, 0.16f), m, q, true, g);
                    BoxRot("Croix_H", p + q * new Vector3(0f, 1.45f, 0.8f), new Vector3(0.8f, 0.16f, 0.16f), m, q, false, g);
                    BoxRot("Tertre", p + q * new Vector3(0f, 0.12f, -0.1f), new Vector3(1f, 0.25f, 1.8f), "moss", q, false, g);
                }
                else
                {
                    // Tomb chest.
                    BoxRot("Coffre", p + q * new Vector3(0f, 0.5f, 0f), new Vector3(1.2f, 1f, 2.2f), "stone", q, true, g);
                    BoxRot("Coffre_Dessus", p + q * new Vector3(0f, 1.08f, 0f), new Vector3(1.4f, 0.16f, 2.4f), "stoneDark", q, true, g);
                }
            }
    }

    /// <summary>Ground clutter from the kit: mud, grass, stones, roots, ivy (no colliders).</summary>
    static void BuildDecor()
    {
        var d = Group("Decor_Sol");
        string[] patches = { "Assets/Ground/EA03_Environment_Mud_02_PRE", "Assets/Ground/EA03_Environment_Mud_04_PRE", "Assets/Ground/EA_Swamp_Mud_Half_01a_PRE",
            "Assets/Ground/EA_Swamp_Grass_Hill_Dead_01a_PRE", "Assets/Ground/EA_Swamp_Grass_Hill_Dead_01c_PRE", "Assets/Ground/EA_Swamp_Grass_Hill_Dead_01d_PRE",
            "Assets/Roads/EA_Swamp_Stones_04c_PRE", "Assets/Nature/EA_Swamp_Stones_02a_PRE" };
        for (int i = 0; i < 46; i++)
        {
            Vector3 p = new Vector3(R(-42f, 42f), 0.03f, R(-42f, 42f));
            PlaceBounds(patches[rng.Next(patches.Length)], p, R(0f, 360f), 1f, d, false, true);
        }
        string[] tufts = { "Assets/Nature/EA_Swamp_Grass_01f_PRE", "Assets/Nature/EA_Swamp_Grass_02b_PRE", "Assets/Nature/EA_Swamp_Grass_04a_PRE",
            "Assets/Nature/EA_Swamp_Grass_04c_PRE", "Assets/Nature/EA_Swamp_Grass_01j_PRE", "Assets/Nature/EA_Swamp_Leaf_01b_PRE", "Assets/Nature/EA_Swamp_Grass_Mud_01i_PRE" };
        for (int i = 0; i < 90; i++)
        {
            Vector3 p = new Vector3(R(-43f, 43f), 0f, R(-43f, 43f));
            Place(tufts[rng.Next(tufts.Length)], p, R(0f, 360f), R(0.8f, 1.2f), d, false);
        }
        // Roots at the foot of the enclosure, ivy on some walls.
        for (int i = 0; i < 10; i++)
        {
            float a = R(-40f, 40f);
            int side = rng.Next(4);
            Vector3 p = side == 0 ? new Vector3(a, 0f, 42.8f) : side == 1 ? new Vector3(a, 0f, -42.8f) : side == 2 ? new Vector3(42.8f, 0f, a) : new Vector3(-42.8f, 0f, a);
            Place(rng.NextDouble() < 0.5 ? "Assets/Nature/EA_Swamp_Root_03c_PRE" : "Assets/Nature/EA_Environment_Nature_Root_2c_PRE", p, R(0f, 360f), 0.8f, d, false);
        }
        Vector3[] ivy = { new Vector3(-13.35f, 2.2f, -15f), new Vector3(13.35f, 3.2f, -20f), new Vector3(-30.35f, 3f, 18f), new Vector3(32.35f, 2.5f, -27f), new Vector3(-10f, 6f, 33.2f), new Vector3(10f, 8f, 33.2f) };
        float[] ivyYaw = { -90f, 90f, -90f, 90f, 180f, 180f };
        for (int i = 0; i < ivy.Length; i++) Place(i % 2 == 0 ? "Assets/Nature/EA_Nature_Ivy_01a_PRE" : "Assets/Nature/EA_Nature_Ivy_01c_PRE", ivy[i], ivyYaw[i], 1.3f, d, false);
        // Candles at the mausoleum door and on the monument.
        Vector3[] candles = { new Vector3(-27.4f, 0f, -5.6f), new Vector3(-24.6f, 0f, -5.6f), new Vector3(-1.2f, 2.75f, 2.8f), new Vector3(1.1f, 2.75f, 5.1f) };
        for (int i = 0; i < candles.Length; i++)
            Place(i % 2 == 0 ? "Assets/Halloween/EA_Candle_01a_PRE" : "Assets/Halloween/EA_Candle_01c_PRE", candles[i], R(0f, 360f), 0.35f, d, false, i < 2 ? 1 : 0);
    }

    static Vector3 RandomFreePoint(float clearance)
    {
        for (int tries = 0; tries < 60; tries++)
        {
            Vector3 p = new Vector3(R(-38f, 38f), 0f, R(-38f, 38f));
            if (new Vector2(p.x, p.z - 16f).magnitude < 9f) continue;      // boss start
            if (new Vector2(p.x, p.z + 38f).magnitude < 6f) continue;      // player start
            if (Mathf.Abs(p.x) < 4.5f && p.z < 2f) continue;               // central lane from spawn to the boss
            Physics.SyncTransforms();
            if (Physics.CheckBox(p + Vector3.up * 1.5f, new Vector3(clearance / 2f, 1.4f, clearance / 2f))) continue;
            return p;
        }
        return new Vector3(R(-30f, 30f), 0f, R(-30f, 30f));
    }

    // ================================================================ player

    static void BuildPlayer(GameManager gm, Transform spawn, Color fog)
    {
        var player = new GameObject("Player");
        player.layer = 2;
        player.transform.position = spawn.position;
        var cc = player.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.4f;
        cc.center = new Vector3(0f, 0.9f, 0f);
        cc.stepOffset = 0.45f;
        cc.slopeLimit = 50f;
        cc.skinWidth = 0.04f;
        cc.minMoveDistance = 0f;

        var holder = new GameObject("CameraHolder").transform;
        holder.SetParent(player.transform, false);
        holder.localPosition = new Vector3(0f, 1.62f, 0f);

        var camGo = new GameObject("MainCamera");
        camGo.tag = "MainCamera";
        camGo.transform.SetParent(holder, false);
        var cam = camGo.AddComponent<Camera>();
        cam.fieldOfView = 90f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 320f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = fog;
        cam.cullingMask = ~(1 << 8);
        camGo.AddComponent<AudioListener>();
        var camFX = camGo.AddComponent<CameraFX>();
        camFX.cam = cam;

        var vmGo = new GameObject("ViewModelCamera");
        vmGo.transform.SetParent(camGo.transform, false);
        var vm = vmGo.AddComponent<Camera>();
        vm.clearFlags = CameraClearFlags.Depth;
        vm.cullingMask = 1 << 8;
        vm.fieldOfView = 62f;
        vm.nearClipPlane = 0.01f;
        vm.farClipPlane = 6f;
        vm.depth = 1f;

        // Sword (view model).
        var sword = new GameObject("Sword").transform;
        sword.gameObject.layer = 8;
        sword.SetParent(camGo.transform, false);
        // Rusty Sword model (Asset Store), pommel at -0.12, 1.32 m long, blade width along Z.
        var swordModel = AssetDatabase.LoadAssetAtPath<GameObject>(SwordPrefab);
        if (swordModel)
        {
            var sm = ModelFit.Fit(swordModel, sword, Quaternion.Euler(0f, 90f, 0f), 1, 1.32f, -0.12f, 8);
            foreach (var r in sm.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
        }
        else
        {
            VM("Poignee", sword, new Vector3(0f, 0.04f, 0f), new Vector3(0.036f, 0.26f, 0.036f), "wood");
            VM("Lame", sword, new Vector3(0f, 0.68f, 0f), new Vector3(0.022f, 0.96f, 0.07f), "swordSteel");
        }
        var tip = new GameObject("Tip").transform;
        tip.SetParent(sword, false);
        tip.localPosition = new Vector3(0f, 1.2f, 0f);

        var vial = VM("Fiole", camGo.transform, new Vector3(-0.22f, -0.24f, 0.45f), new Vector3(0.06f, 0.1f, 0.06f), "vial");

        var motor = player.AddComponent<PlayerMotor>();
        motor.cameraHolder = holder;
        motor.camFX = camFX;
        var combat = player.AddComponent<PlayerCombat>();
        combat.motor = motor;
        combat.camFX = camFX;
        combat.cam = cam;
        var svm = player.AddComponent<SwordViewModel>();
        svm.sword = sword;
        svm.tip = tip;
        svm.vial = vial;
        svm.motor = motor;
        combat.sword = svm;

        gm.player = motor;
        gm.playerCombat = combat;
    }

    static GameObject VM(string name, Transform parent, Vector3 pos, Vector3 size, string mat, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.layer = 8;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = size;
        Object.DestroyImmediate(go.GetComponent<BoxCollider>());
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mats[mat];
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return go;
    }
}
