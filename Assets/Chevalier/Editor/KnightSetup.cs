using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Construit tout le Chevalier depuis les données exportées de Blender (Assets/Chevalier/Data) :
/// maillages, matériaux, prefab du boss, prefab du bras mécanique, scène Arena_Chevalier (copie de l'arène
/// actuelle où le Colosse est remplacé par le Chevalier) et build Windows.
/// Menu : Purificateur > Chevalier > ...
/// </summary>
public static class KnightSetup
{
    const string Root = "Assets/Chevalier";
    const string DataKnight = Root + "/Data/Chevalier";
    const string DataArm = Root + "/Data/BrasMeca";
    const string DataFlask = Root + "/Data/FioleEnergie";
    const string GenDir = Root + "/Generated";
    const string MatDir = Root + "/Materials";
    const string PrefabDir = Root + "/Prefabs";
    const string KnightPrefab = PrefabDir + "/Chevalier.prefab";
    const string ArmPrefab = PrefabDir + "/BrasMeca.prefab";
    const string FlaskPrefab = PrefabDir + "/FioleEnergie.prefab";
    const string SourceScene = "Assets/Scenes/Arena.unity";
    const string KnightScene = "Assets/Scenes/Arena_Chevalier.unity";
    const int BossLayer = 9;

    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static readonly Dictionary<string, string[]> subNames = new Dictionary<string, string[]>();

    [MenuItem("Purificateur/Chevalier/Tout construire (maillages, prefabs, scène)")]
    public static void BuildAll()
    {
        ImportAssets();
        BuildKnightPrefab();
        BuildArmPrefab();
        BuildFlaskPrefab();
        BuildScene();
        Debug.Log("[Chevalier] Terminé : ouvrir " + KnightScene + " et lancer.");
    }

    [MenuItem("Purificateur/Chevalier/Build Windows (Chevalier + Colosse)")]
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
            outDir = Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.DesktopDirectory), "Purificateur_Chevalier");
        Directory.CreateDirectory(outDir);
        var scenes = new List<string> { KnightScene };
        if (File.Exists(SourceScene)) scenes.Add(SourceScene);
        var opts = new BuildPlayerOptions
        {
            scenes = scenes.ToArray(),
            locationPathName = Path.Combine(outDir, "Purificateur.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        var report = BuildPipeline.BuildPlayer(opts);
        Debug.Log("[Chevalier] Build : " + report.summary.result + " -> " + opts.locationPathName);
        if (report.summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded && Application.isBatchMode)
            EditorApplication.Exit(1);
    }

    /// <summary>Pour la ligne de commande : -executeMethod KnightSetup.BatchBuildAll</summary>
    public static void BatchBuildAll()
    {
        // « -arena » : reconstruit d'abord la scène du cimetière (lumières), que la scène du Chevalier recopie
        if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-arena") >= 0) ArenaBuilder.BuildScene();
        BuildAll();
        BuildWindows();
    }

    // ================================================================== import

    [MenuItem("Purificateur/Chevalier/1. Importer maillages et matériaux")]
    public static void ImportAssets()
    {
        Directory.CreateDirectory(GenDir);
        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);
        AssetDatabase.Refresh();
        SetupTextures();
        foreach (var dir in new[] { DataKnight, DataArm, DataFlask })
            foreach (var guid in AssetDatabase.FindAssets("t:TextAsset", new[] { dir }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".bytes")) continue;
                ImportMesh(path);
            }
        CreateMaterials();
        AssetDatabase.SaveAssets();
    }

    static void SetupTextures()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Textures" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (!ti) continue;
            bool changed = false;
            string n = Path.GetFileNameWithoutExtension(path);
            if (n.EndsWith("_Normal") && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (n.EndsWith("_MaskMap") && ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
            if (n.StartsWith("FX_"))
            {
                if (!ti.alphaIsTransparency) { ti.alphaIsTransparency = true; changed = true; }
                if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; changed = true; }
            }
            if (ti.anisoLevel < 4 && !n.StartsWith("FX_")) { ti.anisoLevel = 4; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
    }

    static void ImportMesh(string path)
    {
        var ta = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
        string name = Path.GetFileNameWithoutExtension(path);
        string folder = path.Contains("/BrasMeca/") ? "BrasMeca_" : path.Contains("/FioleEnergie/") ? "Fiole_" : "";
        using (var br = new BinaryReader(new MemoryStream(ta.bytes)))
        {
            if (new string(br.ReadChars(4)) != "KMSH") { Debug.LogError("[Chevalier] format inconnu : " + path); return; }
            br.ReadInt32();
            int nv = br.ReadInt32(), ns = br.ReadInt32();
            var v = new Vector3[nv]; var n = new Vector3[nv]; var uv = new Vector2[nv]; var c = new Color32[nv]; var tan = new Vector4[nv];
            for (int i = 0; i < nv; i++) v[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            for (int i = 0; i < nv; i++) n[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
            for (int i = 0; i < nv; i++) uv[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
            for (int i = 0; i < nv; i++) c[i] = new Color32(br.ReadByte(), br.ReadByte(), br.ReadByte(), br.ReadByte());
            for (int i = 0; i < nv; i++)
            {
                // tangente quelconque perpendiculaire à la normale (le shader Armure est triplanaire)
                Vector3 a = Mathf.Abs(n[i].y) < 0.99f ? Vector3.up : Vector3.right;
                Vector3 t = Vector3.Cross(a, n[i]).normalized;
                tan[i] = new Vector4(t.x, t.y, t.z, 1f);
            }
            var names = new string[ns];
            var tris = new int[ns][];
            for (int s = 0; s < ns; s++)
            {
                int l = br.ReadInt32();
                names[s] = System.Text.Encoding.UTF8.GetString(br.ReadBytes(l));
                int ni = br.ReadInt32();
                tris[s] = new int[ni];
                for (int i = 0; i < ni; i++) tris[s][i] = br.ReadInt32();
            }
            string assetPath = GenDir + "/" + folder + name + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            bool isNew = mesh == null;
            if (isNew) mesh = new Mesh();
            mesh.Clear();
            mesh.name = folder + name;
            mesh.indexFormat = nv > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            mesh.vertices = v; mesh.normals = n; mesh.uv = uv; mesh.colors32 = c; mesh.tangents = tan;
            mesh.subMeshCount = ns;
            for (int s = 0; s < ns; s++) mesh.SetTriangles(tris[s], s);
            mesh.RecalculateBounds();
            if (isNew) AssetDatabase.CreateAsset(mesh, assetPath);
            else EditorUtility.SetDirty(mesh);
            subNames[assetPath] = names;
        }
    }

    // ================================================================== matériaux

    static Texture2D Tex(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Textures/" + n + ".png");

    static Material Mat(string name, Shader s)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(s); AssetDatabase.CreateAsset(m, path); }
        m.shader = s;
        mats[name] = m;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material Armure(string name, string tex, Color tint, float scale, float metal, float smooth, float wear, float emit = 1f, float veinBase = 0.18f)
    {
        var m = Mat(name, Shader.Find("Purificateur/Chevalier/Armure"));
        m.SetTexture("_MainTex", Tex(tex + "_BaseColor"));
        m.SetTexture("_BumpMap", Tex(tex + "_Normal"));
        m.SetTexture("_MaskMap", Tex(tex + "_MaskMap"));
        m.SetColor("_Tint", tint);
        m.SetFloat("_Scale", scale);
        m.SetFloat("_Metal", metal);
        m.SetFloat("_Smooth", smooth);
        m.SetFloat("_Wear", wear);
        m.SetFloat("_EmitScale", emit);
        m.SetFloat("_VeinBase", veinBase);
        m.SetFloat("_IsRune", 0f);
        m.enableInstancing = false;
        return m;
    }

    static Material Fx(string name, string tex, Color tint, bool additive)
    {
        var m = Mat(name, Shader.Find("Purificateur/Chevalier/FX"));
        m.SetTexture("_MainTex", tex != null ? Tex(tex) : null);
        m.SetColor("_TintColor", tint);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
        m.renderQueue = 3000;
        return m;
    }

    static void CreateMaterials()
    {
        mats.Clear();
        Armure("acier", "Acier", Color.white, 3f, 1f, 1f, 1f, 1f);
        Armure("acier_lame", "Acier", new Color(1.2f, 1.2f, 1.25f), 2.5f, 1f, 1.25f, 1.5f, 1f);
        Armure("acier_clair", "Acier", new Color(2.2f, 2.15f, 2.1f), 3f, 1f, 1.1f, 0.6f, 1f);
        Armure("coeur", "Acier", new Color(0.65f, 0.68f, 0.8f), 6f, 1f, 1.3f, 0.7f, 1f);
        Armure("laiton", "Acier", new Color(1.3f, 1.6f, 2.4f), 8f, 1f, 1.3f, 0.6f, 0.4f);
        var cuir = Armure("cuir", "Cuir", Color.white, 4f, 0f, 1f, 0.3f, 0f);
        cuir.SetColor("_WearColor", new Color(0.12f, 0.08f, 0.05f));
        Armure("maille", "Maille", Color.white, 6f, 1f, 1f, 0f, 0f);
        Armure("tissu", "Tissu", Color.white, 3f, 0f, 1f, 0f, 0f);
        var vide = Armure("vide", "Acier", Color.black, 1f, 0f, 0f, 0f, 0f);
        vide.SetFloat("_Cavity", 0f);
        Armure("lueur", "Acier", new Color(0.05f, 0.1f, 0.2f), 3f, 0f, 0.9f, 0f, 2.2f, 0.4f);
        Armure("lueur_douce", "Acier", new Color(0.05f, 0.1f, 0.2f), 3f, 0f, 0.9f, 0f, 1.1f, 0.55f);
        Armure("conduit", "Acier", new Color(0.6f, 0.8f, 1.2f), 6f, 0.7f, 1.2f, 0.2f, 0.4f, 0.3f);
        var rune = Armure("rune", "Acier", new Color(0.05f, 0.1f, 0.2f), 3f, 0f, 0.9f, 0f, 3f, 0.5f);
        rune.SetFloat("_IsRune", 1f);

        Mat("verre", Shader.Find("Purificateur/Chevalier/Verre"));

        var cape = Mat("cape", Shader.Find("Purificateur/Chevalier/Tissu"));
        cape.SetTexture("_MainTex", Tex("Tissu_BaseColor"));
        cape.SetTexture("_BumpMap", Tex("Tissu_Normal"));
        cape.SetVector("_Tiling", new Vector4(2f, 3f, 0f, 0f));
        cape.SetFloat("_TearFrom", 0.5f);
        cape.SetColor("_Tint", new Color(0.62f, 0.6f, 0.6f));   // laine noircie, pas du feutre gris
        cape.SetFloat("_Slit", 0f);  // cape entière : le point faible est sur les épaules et la tête
        var tabard = Mat("tabard", Shader.Find("Purificateur/Chevalier/Tissu"));
        tabard.CopyPropertiesFromMaterial(cape);
        tabard.SetFloat("_TearFrom", 0.6f);
        tabard.SetFloat("_TearHoles", 0.06f);
        tabard.SetFloat("_Slit", 0f);

        Fx("fx_onde", null, new Color(0.35f, 0.75f, 2.6f, 1f), true);
        Fx("fx_petale", "FX_Petale", new Color(0.75f, 1.1f, 2.2f, 1f), false);
        Fx("fx_flocon", "FX_Flocon", new Color(0.6f, 1.0f, 3.0f, 1f), true);
        Fx("fx_halo", "FX_Halo", new Color(0.5f, 0.85f, 2.6f, 1f), true);
    }

    static Material MatFor(string partName, string sub)
    {
        if (sub == "tissu" && partName.StartsWith("Tabard")) return mats["tabard"];
        return mats.TryGetValue(sub, out var m) ? m : mats["acier"];
    }

    // ================================================================== rig JSON

    [System.Serializable] class BoneData { public string name; public string parent; public float[] pos; public float[] rot; }
    [System.Serializable] class PartData { public string name; public string bone; public string mesh; }
    [System.Serializable] class Sockets { public float[] valve; public float[] gorge; public float[] coeur; public float[] epaule_r; public float[] epaule_l; public float[] tete; }
    [System.Serializable] class Lengths { public float bras; public float avantbras; public float cuisse; public float jambe; public float cheville; public float lame; }
    [System.Serializable] class Rig { public BoneData[] bones; public PartData[] parts; public Sockets sockets; public Lengths lengths; }

    static Vector3 V(float[] a) => new Vector3(a[0], a[1], a[2]);

    static Dictionary<string, Transform> BuildRig(Rig rig, Transform root, string meshPrefix, int layer, bool shadows, List<Renderer> renderers)
    {
        var bones = new Dictionary<string, Transform>();
        foreach (var b in rig.bones)
        {
            var go = new GameObject(b.name) { layer = layer };
            go.transform.position = V(b.pos);
            go.transform.rotation = new Quaternion(b.rot[0], b.rot[1], b.rot[2], b.rot[3]);
            bones[b.name] = go.transform;
        }
        foreach (var b in rig.bones)
        {
            Transform parent = !string.IsNullOrEmpty(b.parent) && bones.ContainsKey(b.parent) ? bones[b.parent] : root;
            bones[b.name].SetParent(parent, true);
        }
        foreach (var p in rig.parts)
        {
            string meshPath = GenDir + "/" + meshPrefix + p.mesh + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (!mesh) { Debug.LogError("[Chevalier] maillage manquant : " + meshPath); continue; }
            var go = new GameObject(p.name) { layer = layer };
            go.transform.SetParent(bones[p.bone], false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            string[] names = subNames.TryGetValue(meshPath, out var nn) ? nn : Enumerable.Repeat("acier", mesh.subMeshCount).ToArray();
            r.sharedMaterials = names.Select(n => MatFor(p.name, n)).ToArray();
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.receiveShadows = shadows;
            renderers.Add(r);
            bones[p.name + "#part"] = go.transform;
        }
        return bones;
    }

    static T Part<T>(Dictionary<string, Transform> b, string name) where T : Component => b[name + "#part"].GetComponent<T>();

    static void EnsureLoaded()
    {
        if (mats.Count == 0 || subNames.Count == 0) ImportAssets();
    }

    // ================================================================== prefab du chevalier

    [MenuItem("Purificateur/Chevalier/2. Construire le prefab du Chevalier")]
    public static void BuildKnightPrefab()
    {
        EnsureLoaded();
        var rig = JsonUtility.FromJson<Rig>(AssetDatabase.LoadAssetAtPath<TextAsset>(DataKnight + "/Chevalier_Rig.json").text);
        var root = new GameObject("Chevalier") { layer = BossLayer };
        var boss = root.AddComponent<KnightBoss>();
        boss.bossName = "SIRE AUBRAN, LE CŒUR-HORLOGE";
        var rends = new List<Renderer>();
        var b = BuildRig(rig, root.transform, "", BossLayer, true, rends);

        boss.hips = b["Bassin"]; boss.torso = b["Torse"]; boss.head = b["Tete"]; boss.heartBone = b["Coeur"]; boss.cage = b["Cage"];
        boss.upperR = b["Bras_R"]; boss.lowerR = b["AvantBras_R"]; boss.weapon = b["Arme"];
        boss.upperL = b["Bras_L"]; boss.lowerL = b["AvantBras_L"];
        boss.thighR = b["Cuisse_R"]; boss.shinR = b["Jambe_R"]; boss.footR = b["Pied_R"];
        boss.thighL = b["Cuisse_L"]; boss.shinL = b["Jambe_L"]; boss.footL = b["Pied_L"];
        boss.tassetR = b["Tassette_R"]; boss.tassetL = b["Tassette_L"]; boss.tabardF = b["Tabard_Av"]; boss.tabardB = b["Tabard_Ar"];
        boss.heartMesh = b["Coeur#part"];
        boss.cageBars = new[] { b["Cage_1#part"], b["Cage_2#part"], b["Cage_0#part"], b["Cage_3#part"], b["Cage_Sternum#part"] };
        var L = rig.lengths;
        boss.upperLen = L.bras; boss.lowerLen = L.avantbras; boss.thighLen = L.cuisse; boss.shinLen = L.jambe; boss.ankleHeight = L.cheville;
        boss.hipsHeight = b["Bassin"].localPosition.y;
        var tip = new GameObject("PointeEpee") { layer = BossLayer }.transform;
        tip.SetParent(boss.weapon, false);
        tip.localPosition = new Vector3(0f, 0f, L.lame > 0f ? L.lame : 1.74f);
        boss.weaponTip = tip;

        // supports du point faible (légèrement sortis de l'armure pour être visables)
        // phase 1 : épaule droite, phase 2 : épaule gauche, phase 3 : tête ; posture brisée : devant le cœur
        boss.socketShoulderR = Socket("Support_EpauleD", boss.upperR, V(rig.sockets.epaule_r));
        boss.socketShoulderL = Socket("Support_EpauleG", boss.upperL, V(rig.sockets.epaule_l));
        boss.socketHead = Socket("Support_Tete", boss.head, V(rig.sockets.tete));
        boss.socketHeart = Socket("Support_Coeur", boss.torso, V(rig.sockets.coeur) + new Vector3(0f, 0f, 0.19f));
        boss.elbowR = b["Coude_R"]; boss.elbowL = b["Coude_L"]; boss.kneeR = b["Genou_R"]; boss.kneeL = b["Genou_L"];
        boss.giantScale = 6f;

        // lumière du cœur (elle suit le cœur quand il est arraché)
        var lg = new GameObject("LumiereCoeur") { layer = BossLayer };
        lg.transform.SetParent(boss.heartMesh, false);
        lg.transform.localPosition = new Vector3(0f, 0f, 0.1f);
        var hl = lg.AddComponent<Light>();
        hl.type = LightType.Point; hl.color = new Color(0.35f, 0.65f, 1f); hl.range = 12f; hl.intensity = 2.5f; hl.shadows = LightShadows.None;
        boss.heartLight = hl;

        // lumière de lune réservée au chevalier (masque = calque du boss) : l'armure noire se détache
        // dès le point d'apparition sans éclairer le sol (pas de taches blanches sur le terrain)
        BossOnlyLight(root.transform, "Lune_Chevalier_Face", new Vector3(38f, 20f, 0f), new Color(0.62f, 0.72f, 1f), 0.55f);
        BossOnlyLight(root.transform, "Lune_Chevalier_Contour", new Vector3(18f, 160f, 0f), new Color(0.7f, 0.82f, 1f), 1.4f);

        boss.core = BuildWeakPoint(boss.socketShoulderR);

        // collisions (les coups d'épée du joueur trouvent BossPart)
        Capsule(boss, boss.hips, new Vector3(0f, -0.05f, 0f), 0.31f, 0.7f, 1, false);
        Capsule(boss, boss.torso, new Vector3(0f, 0.28f, 0f), 0.3f, 0.85f, 1, false);
        Capsule(boss, boss.torso, new Vector3(0f, 0.5f, -0.02f), 0.24f, 1.25f, 0, false); // carrure d'épaule à épaule
        Capsule(boss, boss.head, new Vector3(0f, 0.2f, 0.02f), 0.13f, 0.4f, 1, false);
        foreach (var limb in new[] { boss.thighR, boss.thighL }) Capsule(boss, limb, new Vector3(0f, 0f, 0.29f), 0.145f, 0.66f, 2, false);
        foreach (var limb in new[] { boss.shinR, boss.shinL }) Capsule(boss, limb, new Vector3(0f, 0f, 0.28f), 0.115f, 0.62f, 2, false);
        foreach (var limb in new[] { boss.upperR, boss.upperL }) Capsule(boss, limb, new Vector3(0f, 0f, 0.24f), 0.12f, 0.54f, 2, true);
        foreach (var limb in new[] { boss.lowerR, boss.lowerL }) Capsule(boss, limb, new Vector3(0f, 0f, 0.25f), 0.105f, 0.56f, 2, true);
        var sw = boss.weapon.gameObject.AddComponent<BoxCollider>();
        sw.isTrigger = true; sw.center = new Vector3(0f, 0f, 1.04f); sw.size = new Vector3(0.07f, 0.16f, 2.45f);
        boss.weapon.gameObject.AddComponent<BossPart>().boss = boss;

        // cape simulée
        var capeGo = new GameObject("Cape") { layer = BossLayer };
        capeGo.transform.SetParent(root.transform, false);
        capeGo.AddComponent<MeshFilter>();
        var cr = capeGo.AddComponent<MeshRenderer>();
        cr.sharedMaterial = mats["cape"];
        cr.shadowCastingMode = ShadowCastingMode.TwoSided;
        var cape = capeGo.AddComponent<KnightCape>();
        cape.anchor = boss.torso;
        cape.spheres = new[]
        {
            new KnightCape.Sphere { bone = boss.torso, offset = new Vector3(0f, 0.22f, -0.03f), radius = 0.33f },
            new KnightCape.Sphere { bone = boss.torso, offset = new Vector3(0f, 0.42f, -0.04f), radius = 0.31f },
            new KnightCape.Sphere { bone = boss.hips, offset = new Vector3(0f, -0.08f, 0f), radius = 0.37f },
            new KnightCape.Sphere { bone = boss.torso, offset = boss.torso.InverseTransformPoint(V(rig.sockets.valve)), radius = 0.13f },
            new KnightCape.Sphere { bone = boss.upperR, offset = new Vector3(0f, 0f, 0.02f), radius = 0.22f },
            new KnightCape.Sphere { bone = boss.upperL, offset = new Vector3(0f, 0f, 0.02f), radius = 0.22f },
            new KnightCape.Sphere { bone = boss.upperR, offset = new Vector3(0f, 0f, 0.26f), radius = 0.13f },
            new KnightCape.Sphere { bone = boss.upperL, offset = new Vector3(0f, 0f, 0.26f), radius = 0.13f },
            new KnightCape.Sphere { bone = boss.thighR, offset = new Vector3(0f, 0f, 0.25f), radius = 0.18f },
            new KnightCape.Sphere { bone = boss.thighL, offset = new Vector3(0f, 0f, 0.25f), radius = 0.18f },
            new KnightCape.Sphere { bone = boss.thighR, offset = new Vector3(0f, 0f, 0.5f), radius = 0.15f },
            new KnightCape.Sphere { bone = boss.thighL, offset = new Vector3(0f, 0f, 0.5f), radius = 0.15f },
            new KnightCape.Sphere { bone = boss.shinR, offset = new Vector3(0f, 0f, 0.3f), radius = 0.13f },
            new KnightCape.Sphere { bone = boss.shinL, offset = new Vector3(0f, 0f, 0.3f), radius = 0.13f },
        };
        rends.Add(cr);

        var pulse = root.AddComponent<HeartPulse>();
        pulse.renderers = rends.ToArray();
        pulse.beatLight = hl;
        pulse.beatTransform = boss.heartMesh;
        boss.pulse = pulse;

        boss.fxAdditive = mats["fx_onde"]; boss.petalMat = mats["fx_petale"]; boss.flakeMat = mats["fx_flocon"]; boss.haloMat = mats["fx_halo"];

        PrefabUtility.SaveAsPrefabAsset(root, KnightPrefab);
        Object.DestroyImmediate(root);
        Debug.Log("[Chevalier] Prefab : " + KnightPrefab + " (" + rends.Count + " pièces)");
    }

    static void BossOnlyLight(Transform parent, string name, Vector3 euler, Color color, float intensity)
    {
        var go = new GameObject(name) { layer = BossLayer };
        go.transform.SetParent(parent, false);
        go.transform.localRotation = Quaternion.Euler(euler);
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional; l.color = color; l.intensity = intensity;
        l.shadows = LightShadows.None; l.cullingMask = 1 << BossLayer;
        l.renderMode = LightRenderMode.ForcePixel;
    }

    static Transform Socket(string name, Transform parent, Vector3 worldPos)
    {
        var t = new GameObject(name) { layer = BossLayer }.transform;
        t.position = worldPos;
        t.SetParent(parent, true);
        return t;
    }

    static void Capsule(BossBase boss, Transform t, Vector3 center, float radius, float height, int dir, bool trigger)
    {
        var c = t.gameObject.AddComponent<CapsuleCollider>();
        c.center = center; c.radius = radius; c.height = height; c.direction = dir; c.isTrigger = trigger;
        if (!t.GetComponent<BossPart>()) t.gameObject.AddComponent<BossPart>().boss = boss;
    }

    static WeakPoint BuildWeakPoint(Transform socket)
    {
        var go = new GameObject("PointFaible") { layer = BossLayer };
        go.transform.SetParent(socket, false);
        var wp = go.AddComponent<WeakPoint>();
        var sc = go.AddComponent<SphereCollider>();
        sc.radius = 0.18f;
        wp.col = sc;
        var vis = new GameObject("Lueur") { layer = BossLayer }.transform;
        vis.SetParent(go.transform, false);
        var tmp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        var sphereMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(tmp);
        for (int i = 0; i < 2; i++)
        {
            var g = new GameObject(i == 0 ? "Noyau" : "Halo") { layer = BossLayer };
            g.transform.SetParent(vis, false);
            g.transform.localScale = Vector3.one * (i == 0 ? 0.06f : 0.11f);
            g.AddComponent<MeshFilter>().sharedMesh = sphereMesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = i == 0 ? mats["lueur_douce"] : mats["fx_halo"];
            r.shadowCastingMode = ShadowCastingMode.Off;
        }
        wp.visual = vis;
        var lg = new GameObject("LumierePointFaible") { layer = BossLayer };
        lg.transform.SetParent(go.transform, false);
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point; l.color = new Color(0.35f, 0.7f, 1f); l.range = 6f; l.intensity = 1.8f; l.shadows = LightShadows.None;
        wp.glow = l;
        var hum = go.AddComponent<AudioSource>();
        hum.playOnAwake = false; hum.loop = true; hum.spatialBlend = 1f;
        hum.rolloffMode = AudioRolloffMode.Logarithmic; hum.minDistance = 4f; hum.maxDistance = 60f;
        hum.volume = 0.5f; hum.dopplerLevel = 0f; hum.pitch = 1.5f;
        wp.hum = hum;
        return wp;
    }

    // ================================================================== prefab du bras mécanique

    [MenuItem("Purificateur/Chevalier/3. Construire le prefab du bras mécanique")]
    public static void BuildArmPrefab()
    {
        EnsureLoaded();
        var rig = JsonUtility.FromJson<Rig>(AssetDatabase.LoadAssetAtPath<TextAsset>(DataArm + "/BrasMeca_Rig.json").text);
        var root = new GameObject("BrasMeca") { layer = 2 };
        var rends = new List<Renderer>();
        BuildRig(rig, root.transform, "BrasMeca_", 2, false, rends);
        var pulse = root.AddComponent<HeartPulse>();
        pulse.renderers = rends.ToArray();
        pulse.bpm = 70f;
        pulse.glow = 0.6f;
        PrefabUtility.SaveAsPrefabAsset(root, ArmPrefab);
        Object.DestroyImmediate(root);
        Debug.Log("[Chevalier] Prefab : " + ArmPrefab);
    }

    // ================================================================== prefab de la fiole d'énergie

    [MenuItem("Purificateur/Chevalier/3b. Construire le prefab de la fiole d'énergie")]
    public static void BuildFlaskPrefab()
    {
        EnsureLoaded();
        var rig = JsonUtility.FromJson<Rig>(AssetDatabase.LoadAssetAtPath<TextAsset>(DataFlask + "/FioleEnergie_Rig.json").text);
        var root = new GameObject("FioleEnergie") { layer = 2 };
        BuildRig(rig, root.transform, "Fiole_", 2, false, new List<Renderer>());
        PrefabUtility.SaveAsPrefabAsset(root, FlaskPrefab);
        Object.DestroyImmediate(root);
        Debug.Log("[Chevalier] Prefab : " + FlaskPrefab);
    }

    /// <summary>Met la fiole dans la main mécanique : le soin la craque et le fluide rentre dans le bras.</summary>
    static void WireFlask(PlayerCombat combat, MechArm arm)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(FlaskPrefab), combat.gameObject.scene);
        go.transform.SetParent(arm.root, false);
        go.transform.localPosition = arm.palmOffset;
        var parts = go.GetComponentsInChildren<Transform>(true).GroupBy(t => t.name).ToDictionary(g => g.Key, g => g.First());
        var fc = combat.gameObject.GetComponent<FlaskCrush>();
        if (!fc) fc = combat.gameObject.AddComponent<FlaskCrush>();
        fc.arm = arm; fc.finisher = combat.heartFinisher; fc.cam = combat.cam;
        fc.vial = go.transform; fc.capTop = parts["Haut"]; fc.capBottom = parts["Bas"];
        fc.glass = parts["Verre"].GetComponent<Renderer>(); fc.fluid = parts["Fluide"].GetComponent<Renderer>();
        fc.moteMat = mats["fx_halo"]; fc.shardMat = mats["fx_onde"];
        combat.flaskCrush = fc;
    }

    // ================================================================== scène

    [MenuItem("Purificateur/Chevalier/4. Créer la scène Arena_Chevalier")]
    public static void BuildScene()
    {
        if (!File.Exists(SourceScene)) { Debug.LogError("[Chevalier] scène introuvable : " + SourceScene); return; }
        EnsureLoaded();
        if (!File.Exists(FlaskPrefab)) BuildFlaskPrefab();
        EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo();
        AssetDatabase.DeleteAsset(KnightScene);
        AssetDatabase.CopyAsset(SourceScene, KnightScene);
        var scene = EditorSceneManager.OpenScene(KnightScene, OpenSceneMode.Single);

        var gm = Object.FindFirstObjectByType<GameManager>();
        Vector3 pos = new Vector3(0f, 0f, 16f);
        float yaw = 180f;
        var colosse = Object.FindFirstObjectByType<Boss>();
        if (colosse)
        {
            pos = colosse.transform.position; yaw = colosse.transform.eulerAngles.y;
            Object.DestroyImmediate(colosse.gameObject);
        }
        var knightGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(KnightPrefab), scene);
        knightGo.transform.SetPositionAndRotation(new Vector3(pos.x, 0f, pos.z), Quaternion.Euler(0f, yaw, 0f));
        gm.boss = knightGo.GetComponent<KnightBoss>();

        var combat = Object.FindFirstObjectByType<PlayerCombat>();
        var cam = combat.cam;
        var armGo = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(ArmPrefab), scene);
        armGo.transform.SetParent(cam.transform, false);
        var arm = combat.gameObject.GetComponent<MechArm>();
        if (!arm) arm = combat.gameObject.AddComponent<MechArm>();
        arm.root = armGo.transform;
        var all = new Dictionary<string, Transform>();
        foreach (var t in armGo.GetComponentsInChildren<Transform>(true)) if (!all.ContainsKey(t.name)) all[t.name] = t;
        arm.palm = all["Main"];
        arm.fingers = Enumerable.Range(0, 12).Select(i => all["Doigt" + (i / 3) + "_" + (i % 3)]).ToArray();
        arm.thumb = Enumerable.Range(0, 3).Select(i => all["Pouce_" + i]).ToArray();
        arm.pulse = armGo.GetComponent<HeartPulse>();
        var hf = combat.gameObject.GetComponent<HeartFinisher>();
        if (!hf) hf = combat.gameObject.AddComponent<HeartFinisher>();
        hf.arm = arm; hf.motor = combat.motor; hf.combat = combat; hf.sword = combat.sword; hf.cam = cam;
        combat.heartFinisher = hf;
        WireFlask(combat, arm);

        if (!Object.FindFirstObjectByType<BossSceneSwitch>()) gm.gameObject.AddComponent<BossSceneSwitch>();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        var list = EditorBuildSettings.scenes.Where(s => s.path != KnightScene).ToList();
        list.Insert(0, new EditorBuildSettingsScene(KnightScene, true));
        EditorBuildSettings.scenes = list.ToArray();
        AssetDatabase.SaveAssets();
        Debug.Log("[Chevalier] Scène : " + KnightScene);
    }
}
