using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Generates the greybox arena scene (Paris square in ruins), the player, the boss and the managers,
/// then optionally builds the Windows player.
/// Menu: Purificateur > Rebuild Arena Scene / Build Windows.
/// Command line: -executeMethod ArenaBuilder.BuildAll
/// </summary>
public static class ArenaBuilder
{
    const string ScenePath = "Assets/Scenes/Arena.unity";
    const string MatDir = "Assets/Materials";

    static Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static Transform envRoot;
    static System.Random rng;

    [MenuItem("Purificateur/Rebuild Arena Scene")]
    public static void BuildScene()
    {
        rng = new System.Random(42);
        Directory.CreateDirectory("Assets/Scenes");
        Directory.CreateDirectory(MatDir);
        CreateMaterials();

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ------------------------------------------------------------ lighting & atmosphere
        Color fog = new Color(0.15f, 0.17f, 0.22f);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.36f, 0.4f, 0.52f);
        RenderSettings.ambientEquatorColor = new Color(0.23f, 0.24f, 0.29f);
        RenderSettings.ambientGroundColor = new Color(0.09f, 0.09f, 0.1f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = 0.0105f;
        RenderSettings.fogColor = fog;
        RenderSettings.skybox = null;

        var moon = new GameObject("Lune").AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = new Color(0.66f, 0.74f, 0.95f);
        moon.intensity = 1.0f;
        moon.shadows = LightShadows.Soft;
        moon.shadowStrength = 0.75f;
        moon.transform.rotation = Quaternion.Euler(38f, -35f, 0f);

        envRoot = new GameObject("Arene").transform;

        BuildGround();
        BuildPerimeter();
        BuildInterior();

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
        };
        gm.boss = BossBuilder.Build(new Vector3(0f, 0f, 16f), 180f, bm);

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
        var grey = Shader.Find("Purificateur/Greybox");
        var unlit = Shader.Find("Unlit/Color");
        var std = Shader.Find("Standard");
        Grey("ground", grey, new Color(0.34f, 0.34f, 0.37f), 0.4f, 0.05f);
        Grey("stone", grey, new Color(0.62f, 0.58f, 0.52f), 0.22f, 0.08f);
        Grey("stoneDark", grey, new Color(0.38f, 0.37f, 0.36f), 0.25f, 0.06f);
        Grey("zinc", grey, new Color(0.33f, 0.38f, 0.45f), 0.25f, 0.35f);
        Grey("wood", grey, new Color(0.32f, 0.25f, 0.18f), 0.2f, 0.05f);
        Grey("window", grey, new Color(0.07f, 0.08f, 0.1f), 0.0f, 0.5f);
        Grey("tree", grey, new Color(0.17f, 0.15f, 0.14f), 0.15f, 0.02f);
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

    static float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static Transform Group(string name)
    {
        var t = new GameObject(name).transform;
        t.SetParent(envRoot, false);
        return t;
    }

    // ================================================================ arena

    static void BuildGround()
    {
        var g = Group("Sol");
        Box("Sol", new Vector3(0f, -0.5f, 0f), new Vector3(130f, 1f, 130f), "ground", 0f, true, g);
        // Paving bands to break the surface.
        Box("Pave_NS", new Vector3(0f, 0.01f, 0f), new Vector3(8f, 0.02f, 90f), "stoneDark", 0f, false, g);
        Box("Pave_EW", new Vector3(0f, 0.01f, 0f), new Vector3(90f, 0.02f, 8f), "stoneDark", 0f, false, g);
    }

    static void BuildPerimeter()
    {
        var g = Group("Facades");
        // Four rows of Haussmann-like blocks facing the square.
        for (int side = 0; side < 4; side++)
        {
            float pos = -58f;
            int i = 0;
            while (pos < 58f)
            {
                float w = R(11f, 17f);
                float h = R(17f, 23f);
                float along = pos + w / 2f;
                BuildBlock(g, side, along, w, h, i++);
                pos += w;
            }
        }
    }

    /// <summary>side 0 = north (faces -Z), 1 = south (faces +Z), 2 = west (faces +X), 3 = east (faces -X).</summary>
    static void BuildBlock(Transform parent, int side, float along, float w, float h, int index)
    {
        const float facade = 45f, depth = 12f;
        var block = new GameObject("Immeuble_" + side + "_" + index).transform;
        block.SetParent(parent, false);

        // Local frame: x along the facade, z pointing into the square (inward normal), origin on the facade line.
        Vector3 inward, alongDir, origin;
        switch (side)
        {
            case 0: inward = Vector3.back; alongDir = Vector3.right; origin = new Vector3(along, 0f, facade); break;
            case 1: inward = Vector3.forward; alongDir = Vector3.right; origin = new Vector3(along, 0f, -facade); break;
            case 2: inward = Vector3.right; alongDir = Vector3.forward; origin = new Vector3(-facade, 0f, along); break;
            default: inward = Vector3.left; alongDir = Vector3.forward; origin = new Vector3(facade, 0f, along); break;
        }
        Quaternion rot = Quaternion.LookRotation(inward, Vector3.up);
        System.Func<float, float, float, Vector3> P = (x, y, z) => origin + alongDir * x + Vector3.up * y + inward * z;

        // Main mass (behind the facade line).
        BoxRot("Masse", P(0f, h / 2f, -depth / 2f), new Vector3(w, h, depth), "stone", rot, true, block);
        // Ground floor band (shops / arcades).
        BoxRot("RezDeChaussee", P(0f, 2.2f, 0.05f), new Vector3(w - 0.4f, 4.4f, 0.12f), "stoneDark", rot, false, block);
        // Balconies: walkable ledges at the 2nd and 5th floors (wallrun and perches).
        BoxRot("Balcon_2", P(0f, 7.2f, 0.45f), new Vector3(w - 0.6f, 0.3f, 0.9f), "stoneDark", rot, true, block);
        BoxRot("Rambarde_2", P(0f, 7.75f, 0.85f), new Vector3(w - 0.6f, 0.8f, 0.08f), "swordDark", rot, false, block);
        if (h > 18f)
        {
            BoxRot("Balcon_5", P(0f, 15.4f, 0.4f), new Vector3(w - 0.6f, 0.25f, 0.8f), "stoneDark", rot, true, block);
            BoxRot("Rambarde_5", P(0f, 15.9f, 0.76f), new Vector3(w - 0.6f, 0.7f, 0.08f), "swordDark", rot, false, block);
        }
        // Cornice.
        BoxRot("Corniche", P(0f, h - 0.3f, 0.3f), new Vector3(w, 0.6f, 0.6f), "stoneDark", rot, false, block);
        // Mansard roof in zinc + chimneys.
        BoxRot("Mansarde", P(0f, h + 1.6f, -depth / 2f - 0.5f), new Vector3(w - 0.8f, 3.2f, depth - 2f), "zinc", rot, true, block);
        for (int c = 0; c < 2; c++)
            BoxRot("Cheminee", P(R(-w / 3f, w / 3f), h + 4f, -depth / 2f + R(-2f, 2f)), new Vector3(1.2f, 2.4f, 0.8f), "stoneDark", rot, false, block);
        // Windows.
        int cols = Mathf.Max(2, Mathf.FloorToInt(w / 3f));
        float[] rows = { 5.8f, 9.8f, 13.6f, 17.4f };
        foreach (float wy in rows)
        {
            if (wy > h - 2f) break;
            for (int c = 0; c < cols; c++)
            {
                float wx = -w / 2f + (c + 0.5f) * (w / cols);
                bool lit = rng.NextDouble() < 0.07;
                BoxRot("Fenetre", P(wx, wy, 0.04f), new Vector3(1.2f, 2.2f, 0.06f), lit ? "windowLit" : "window", rot, false, block);
            }
        }
    }

    static void BuildInterior()
    {
        // ---------------------------------------------------------- spawn plaza (south)
        var south = Group("Place_Sud");
        // Overturned carriage.
        BoxRot("Caleche", new Vector3(-8f, 1.1f, -30f), new Vector3(4.6f, 2.2f, 2.2f), "wood", Quaternion.Euler(0f, 20f, 80f), true, south);
        BoxRot("Roue_1", new Vector3(-6.6f, 1.2f, -28.8f), new Vector3(0.3f, 1.6f, 1.6f), "swordDark", Quaternion.Euler(0f, 20f, 45f), true, south);
        BoxRot("Roue_2", new Vector3(-9.6f, 0.5f, -31f), new Vector3(0.3f, 1.6f, 1.6f), "swordDark", Quaternion.Euler(10f, 50f, 15f), true, south);
        // Low barricade to slide under (beam at 1.2 m to 1.7 m).
        Box("Barricade_PoteauG", new Vector3(-3.2f, 0.85f, -27f), new Vector3(0.5f, 1.7f, 0.5f), "wood", 0f, true, south);
        Box("Barricade_PoteauD", new Vector3(3.2f, 0.85f, -27f), new Vector3(0.5f, 1.7f, 0.5f), "wood", 0f, true, south);
        Box("Barricade_Poutre", new Vector3(0f, 1.45f, -27f), new Vector3(6.9f, 0.5f, 0.5f), "wood", 0f, true, south);
        // Crates.
        Box("Caisse_1", new Vector3(9f, 0.6f, -33f), Vector3.one * 1.2f, "wood", 15f, true, south);
        Box("Caisse_2", new Vector3(10.2f, 0.6f, -32.5f), Vector3.one * 1.2f, "wood", -10f, true, south);
        Box("Caisse_3", new Vector3(9.6f, 1.8f, -32.8f), Vector3.one * 1.2f, "wood", 40f, true, south);

        // ---------------------------------------------------------- wallrun walls
        var walls = Group("Murs_Wallrun");
        Box("Mur_W1", new Vector3(-13f, 3f, -18f), new Vector3(0.6f, 6f, 14f), "stone", 0f, true, walls);
        Box("Mur_W2", new Vector3(13f, 3f, -18f), new Vector3(0.6f, 6f, 14f), "stone", 0f, true, walls);
        Box("Mur_W3", new Vector3(-7f, 2.75f, -6f), new Vector3(12f, 5.5f, 0.6f), "stone", 25f, true, walls);
        Box("Mur_W4", new Vector3(8f, 2.75f, -4f), new Vector3(12f, 5.5f, 0.6f), "stone", -25f, true, walls);
        Box("Mur_W5", new Vector3(-30f, 3.5f, 22f), new Vector3(0.6f, 7f, 16f), "stone", 0f, true, walls);
        Box("Mur_W6", new Vector3(32f, 3.5f, -24f), new Vector3(0.6f, 7f, 16f), "stone", 0f, true, walls);
        Box("Mur_W7", new Vector3(-21f, 3f, 25f), new Vector3(10f, 6f, 0.6f), "stone", -15f, true, walls);
        // Broken wall with a hole (wallrun + slide through).
        Box("Mur_Casse_Bas_G", new Vector3(16f, 1.5f, 24f), new Vector3(5f, 3f, 0.6f), "stone", 10f, true, walls);
        Box("Mur_Casse_Haut", new Vector3(19.4f, 4.5f, 24.6f), new Vector3(12f, 3f, 0.6f), "stone", 10f, true, walls);
        Box("Mur_Casse_Bas_D", new Vector3(23f, 1.5f, 25.2f), new Vector3(4f, 3f, 0.6f), "stone", 10f, true, walls);

        // ---------------------------------------------------------- fountain (center)
        var fountain = Group("Fontaine");
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI / 4f;
            Vector3 p = new Vector3(Mathf.Sin(a) * 6f, 0.45f, 4f + Mathf.Cos(a) * 6f);
            Box("Bassin_" + i, p, new Vector3(4.9f, 0.9f, 0.8f), "stoneDark", a * Mathf.Rad2Deg + 90f, true, fountain);
        }
        Box("Socle", new Vector3(0f, 1.25f, 4f), new Vector3(2.2f, 2.5f, 2.2f), "stone", 0f, true, fountain);
        BoxRot("Statue_Debris_1", new Vector3(0.3f, 3.1f, 4.2f), new Vector3(1.0f, 1.4f, 0.8f), "stone", Quaternion.Euler(10f, 30f, 25f), true, fountain);
        BoxRot("Statue_Debris_2", new Vector3(2.8f, 0.4f, 6.5f), new Vector3(1.6f, 0.8f, 0.9f), "stone", Quaternion.Euler(0f, 60f, 10f), true, fountain);

        // ---------------------------------------------------------- west: ruined house + tower + bridge
        var west = Group("Maison_Ouest");
        Vector3 hc = new Vector3(-26f, 0f, 0f);
        float hh = 6f;
        Box("Maison_Mur_N", hc + new Vector3(0f, hh / 2f, 4.5f), new Vector3(9.6f, hh, 0.6f), "stone", 0f, true, west);
        Box("Maison_Mur_O", hc + new Vector3(-4.5f, hh / 2f, 0f), new Vector3(0.6f, hh, 9f), "stone", 0f, true, west);
        Box("Maison_Mur_S_G", hc + new Vector3(-3f, hh / 2f, -4.5f), new Vector3(3.6f, hh, 0.6f), "stone", 0f, true, west);
        Box("Maison_Mur_S_D", hc + new Vector3(3f, hh / 2f, -4.5f), new Vector3(3.6f, hh, 0.6f), "stone", 0f, true, west);
        Box("Maison_Linteau_S", hc + new Vector3(0f, 5f, -4.5f), new Vector3(2.4f, 2f, 0.6f), "stone", 0f, true, west);
        Box("Maison_Mur_E_Bas", hc + new Vector3(4.5f, 1.25f, 0f), new Vector3(0.6f, 2.5f, 9f), "stone", 0f, true, west);
        Box("Maison_Mur_E_Haut", hc + new Vector3(4.5f, 5.25f, 0f), new Vector3(0.6f, 1.5f, 9f), "stone", 0f, true, west);
        Box("Maison_Mur_E_Pilier", hc + new Vector3(4.5f, 3.5f, 0f), new Vector3(0.6f, 2f, 1.5f), "stone", 0f, true, west);
        Box("Maison_Toit", hc + new Vector3(0f, hh + 0.15f, 2.25f), new Vector3(9.6f, 0.3f, 4.8f), "zinc", 0f, true, west);
        Box("Caisse_Maison_1", new Vector3(-19.2f, 0.6f, 4.2f), Vector3.one * 1.2f, "wood", 10f, true, west);
        Box("Caisse_Maison_2", new Vector3(-20.4f, 1.3f, 2.5f), new Vector3(1.4f, 2.6f, 1.4f), "wood", 0f, true, west);
        Box("Tour_Ouest", new Vector3(-26f, 6f, 6.25f), new Vector3(3.5f, 12f, 3.5f), "stoneDark", 0f, true, west);
        Box("Colonne_Haute", new Vector3(-14f, 6f, 14f), new Vector3(2.5f, 12f, 2.5f), "stoneDark", 0f, true, west);
        Beam("Passerelle", new Vector3(-26f, 11.85f, 6.25f), new Vector3(-14f, 11.85f, 14f), 1.3f, 0.3f, "wood", west);

        // ---------------------------------------------------------- east: aqueduct walkway + high tower
        var east = Group("Aqueduc_Est");
        float ax = 24f;
        float[] pz = { -6f, 2f, 10f, 18f };
        foreach (float z in pz) Box("Aqueduc_Pilier", new Vector3(ax, 4.5f, z), new Vector3(2f, 9f, 2f), "stone", 0f, true, east);
        Box("Aqueduc_Tablier", new Vector3(ax, 9.5f, 6f), new Vector3(2.6f, 1f, 26f), "stoneDark", 0f, true, east);
        for (int i = 0; i < 3; i++)
            Box("Aqueduc_Arche", new Vector3(ax, 8.4f, -2f + i * 8f), new Vector3(2f, 1.2f, 6f), "stone", 0f, true, east);
        Box("Eboulis_1", new Vector3(ax, 1f, -12f), new Vector3(2.4f, 2f, 1.8f), "stoneDark", 0f, true, east);
        Box("Eboulis_2", new Vector3(ax, 2f, -10f), new Vector3(2.4f, 4f, 1.8f), "stoneDark", 0f, true, east);
        Box("Eboulis_3", new Vector3(ax, 3.25f, -8f), new Vector3(2.4f, 6.5f, 1.8f), "stoneDark", 0f, true, east);
        Box("Tour_Est", new Vector3(ax, 7.5f, 21.5f), new Vector3(3f, 15f, 3f), "stoneDark", 0f, true, east);

        // ---------------------------------------------------------- north: church ruin facade with gallery
        var north = Group("Eglise_Nord");
        Box("Eglise_Mur_G", new Vector3(-10f, 7f, 34f), new Vector3(12f, 14f, 1.5f), "stone", 0f, true, north);
        Box("Eglise_Mur_D", new Vector3(10f, 7f, 34f), new Vector3(12f, 14f, 1.5f), "stone", 0f, true, north);
        Box("Eglise_Linteau", new Vector3(0f, 10.5f, 34f), new Vector3(8f, 7f, 1.5f), "stone", 0f, true, north);
        Box("Eglise_Contrefort_G", new Vector3(-17.5f, 8f, 34f), new Vector3(3f, 16f, 3f), "stoneDark", 0f, true, north);
        Box("Eglise_Contrefort_D", new Vector3(17.5f, 8f, 34f), new Vector3(3f, 16f, 3f), "stoneDark", 0f, true, north);
        Box("Eglise_Galerie", new Vector3(0f, 7.85f, 32.55f), new Vector3(30f, 0.3f, 1.4f), "stoneDark", 0f, true, north);
        Box("Eglise_Rosace", new Vector3(0f, 11f, 33.2f), new Vector3(3.2f, 3.2f, 0.1f), "windowLit", 45f * 0f, false, north);
        Beam("Colonne_Effondree", new Vector3(-5f, 0.3f, 24f), new Vector3(-11f, 7.9f, 32.4f), 2f, 0.6f, "stone", north);

        // ---------------------------------------------------------- colonnade (broken columns)
        var cols = Group("Colonnade");
        Vector3[] colPos = { new Vector3(-20f, 0f, -12f), new Vector3(-20f, 0f, -22f), new Vector3(20f, 0f, -10f), new Vector3(21f, 0f, -21f), new Vector3(-34f, 0f, -26f), new Vector3(36f, 0f, 30f) };
        float[] colH = { 8f, 5f, 7f, 9.5f, 6f, 8f };
        for (int i = 0; i < colPos.Length; i++)
        {
            Box("Colonne_" + i, colPos[i] + Vector3.up * colH[i] / 2f, new Vector3(2f, colH[i], 2f), "stone", 0f, true, cols);
            Box("Chapiteau_" + i, colPos[i] + Vector3.up * (colH[i] + 0.25f), new Vector3(2.6f, 0.5f, 2.6f), "stoneDark", 0f, true, cols);
        }

        // ---------------------------------------------------------- pillars around the fight zone
        var ring = Group("Piliers_Arene");
        float[] ringH = { 4f, 6f, 7.5f, 6f, 4.5f };
        for (int i = 0; i < 5; i++)
        {
            float a = (i * 45f + 22.5f) * Mathf.Deg2Rad;
            Vector3 p = new Vector3(Mathf.Sin(a) * 18f, 0f, 8f + Mathf.Cos(a) * 18f);
            Box("Pilier_" + i, p + Vector3.up * ringH[i] / 2f, new Vector3(2f, ringH[i], 2f), "stone", 0f, true, ring);
            Box("Pilier_Chapiteau_" + i, p + Vector3.up * (ringH[i] + 0.2f), new Vector3(2.5f, 0.4f, 2.5f), "stoneDark", 0f, true, ring);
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

        // Portico between the spawn and the fight: pillars + lintel walkway at 6.8 m.
        var portico = Group("Portique");
        float[] porX = { -9f, -5f, 5f, 9f };
        foreach (float x in porX) Box("Portique_Pilier", new Vector3(x, 3f, -14f), new Vector3(1.4f, 6f, 1.4f), "stone", 0f, true, portico);
        Box("Portique_Linteau", new Vector3(0f, 6.4f, -14f), new Vector3(19.4f, 0.8f, 1.6f), "stoneDark", 0f, true, portico);

        // Extra ruined walls (cover, wallrun, hiding from the boss).
        var ruins = Group("Ruines");
        Box("Ruine_SO_1", new Vector3(-30f, 2f, -34f), new Vector3(7f, 4f, 0.6f), "stone", 0f, true, ruins);
        Box("Ruine_SO_2", new Vector3(-33.2f, 2.5f, -31f), new Vector3(0.6f, 5f, 6f), "stone", 0f, true, ruins);
        Box("Ruine_SE_1", new Vector3(29f, 2.5f, -36f), new Vector3(8f, 5f, 0.6f), "stone", 10f, true, ruins);
        Box("Ruine_E_1", new Vector3(36f, 3f, -6f), new Vector3(0.6f, 6f, 9f), "stone", 0f, true, ruins);
        Box("Ruine_N_1", new Vector3(-4f, 2.5f, 21f), new Vector3(7f, 5f, 0.6f), "stone", 70f, true, ruins);
        Box("Ruine_N_2", new Vector3(7f, 2f, 31f), new Vector3(8f, 4f, 0.6f), "stone", -10f, true, ruins);
        Box("Ruine_O_1", new Vector3(-21f, 2.5f, 13f), new Vector3(0.6f, 5f, 6f), "stone", 0f, true, ruins);
        Box("Ruine_O_2", new Vector3(-36f, 3f, 16f), new Vector3(0.6f, 6f, 8f), "stone", 0f, true, ruins);

        // ---------------------------------------------------------- dead trees
        var trees = Group("Arbres_Morts");
        Vector3[] treePos = { new Vector3(-16f, 0f, -28f), new Vector3(18f, 0f, -31f), new Vector3(-35f, 0f, -8f), new Vector3(35f, 0f, 6f), new Vector3(-8f, 0f, 17f), new Vector3(11f, 0f, 15f), new Vector3(-36f, 0f, 34f), new Vector3(36f, 0f, -38f) };
        foreach (var tp in treePos) BuildTree(trees, tp);

        // ---------------------------------------------------------- low cover walls
        var cover = Group("Murets");
        for (int i = 0; i < 12; i++)
        {
            Vector3 p = RandomFreePoint(6f);
            Box("Muret_" + i, new Vector3(p.x, 0.65f, p.z), new Vector3(R(3f, 6f), 1.3f, 0.7f), "stoneDark", R(0f, 180f), true, cover);
        }

        // ---------------------------------------------------------- debris
        var debris = Group("Debris");
        for (int i = 0; i < 45; i++)
        {
            Vector3 p = RandomFreePoint(4f);
            float s = R(0.4f, 1.6f);
            BoxRot("Debris_" + i, new Vector3(p.x, s * 0.35f, p.z), new Vector3(s, s * 0.7f, s * R(0.7f, 1.3f)), rng.NextDouble() < 0.5 ? "stone" : "stoneDark",
                Quaternion.Euler(R(-12f, 12f), R(0f, 360f), R(-12f, 12f)), true, debris);
        }

        // ---------------------------------------------------------- lamps
        var lamps = Group("Lampadaires");
        Vector3[] lampPos = { new Vector3(-10f, 0f, -36f), new Vector3(10f, 0f, -36f), new Vector3(-21f, 0f, -26f), new Vector3(21f, 0f, -26f), new Vector3(-31f, 0f, 9f), new Vector3(31f, 0f, 12f), new Vector3(-9f, 0f, 30f), new Vector3(9f, 0f, 30f) };
        for (int i = 0; i < lampPos.Length; i++)
        {
            var p = lampPos[i];
            Box("Poteau", p + Vector3.up * 2.6f, new Vector3(0.22f, 5.2f, 0.22f), "swordDark", 0f, true, lamps);
            Box("Lanterne", p + Vector3.up * 5.4f, new Vector3(0.5f, 0.6f, 0.5f), "lamp", 45f, false, lamps);
            var lg = new GameObject("Lumiere");
            lg.transform.SetParent(lamps, false);
            lg.transform.position = p + Vector3.up * 5.2f;
            var l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1f, 0.72f, 0.42f);
            l.range = 13f;
            l.intensity = 1.6f;
            l.shadows = LightShadows.None;
        }
    }

    static void BuildTree(Transform parent, Vector3 p)
    {
        float h = R(7f, 10f);
        var t = new GameObject("Arbre").transform;
        t.SetParent(parent, false);
        Box("Tronc", p + Vector3.up * h / 2f, new Vector3(0.9f, h, 0.9f), "tree", R(0f, 90f), true, t);
        int n = 4;
        for (int i = 0; i < n; i++)
        {
            float y = R(h * 0.45f, h * 0.9f);
            float yaw = R(0f, 360f);
            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Vector3 a = p + Vector3.up * y;
            Vector3 b = a + dir * R(2.5f, 4f) + Vector3.up * R(1f, 2.5f);
            Beam("Branche", a, b, 0.35f, 0.35f, "tree", t);
        }
    }

    static Vector3 RandomFreePoint(float clearance)
    {
        for (int tries = 0; tries < 60; tries++)
        {
            Vector3 p = new Vector3(R(-38f, 38f), 0f, R(-38f, 38f));
            if (new Vector2(p.x, p.z - 16f).magnitude < 9f) continue;      // boss start
            if (new Vector2(p.x, p.z + 38f).magnitude < 6f) continue;      // player start
            if (Mathf.Abs(p.x) < 3.5f && p.z < -20f) continue;             // central lane from spawn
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
        VM("Main", sword, new Vector3(0f, -0.03f, 0f), new Vector3(0.1f, 0.12f, 0.13f), "swordDark");
        VM("Poignee", sword, new Vector3(0f, 0.04f, 0f), new Vector3(0.036f, 0.26f, 0.036f), "wood");
        VM("Pommeau", sword, new Vector3(0f, -0.1f, 0f), new Vector3(0.06f, 0.05f, 0.06f), "swordDark");
        VM("Garde", sword, new Vector3(0f, 0.18f, 0f), new Vector3(0.05f, 0.03f, 0.17f), "swordDark");
        VM("Lame", sword, new Vector3(0f, 0.68f, 0f), new Vector3(0.022f, 0.96f, 0.07f), "swordSteel");
        VM("Fil", sword, new Vector3(0f, 0.68f, 0.037f), new Vector3(0.024f, 0.94f, 0.01f), "swordEdge");
        VM("Pointe", sword, new Vector3(0f, 1.16f, 0.0f), new Vector3(0.022f, 0.05f, 0.05f), "swordSteel", Quaternion.Euler(45f, 0f, 0f));
        var tip = new GameObject("Tip").transform;
        tip.SetParent(sword, false);
        tip.localPosition = new Vector3(0f, 1.18f, 0f);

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
