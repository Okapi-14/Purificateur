#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Pack Paris 1890 : règle l'import des textures, crée les matériaux pour le pipeline actif
/// (Built-in, URP ou HDRP), les branche sur les FBX et génère des prefabs (lampes avec Point Light).
/// Menu : Tools > Paris 1890 > Installer le pack
/// </summary>
public static class Paris1890Setup
{
    const string Root = "Assets/Paris1890";

    static readonly string[] Textured = { "Pierre", "Paves", "Fonte", "Zinc", "Bois", "Affiches", "PierreMouille", "PavesMouille" };

    struct Flat { public Color c; public float metal, smooth; public Color emission; public float emissionIntensity; }

    static readonly Dictionary<string, Flat> Flats = new Dictionary<string, Flat>
    {
        { "Menuiserie",   new Flat { c = new Color(0.60f, 0.59f, 0.56f), metal = 0f, smooth = 0.45f } },
        { "Verre",        new Flat { c = new Color(0.13f, 0.14f, 0.15f), metal = 0f, smooth = 0.94f } },
        { "VerreLumiere", new Flat { c = new Color(0.96f, 0.82f, 0.60f), metal = 0f, smooth = 0.7f,
                                     emission = new Color(1f, 0.55f, 0.22f), emissionIntensity = 3f } },
        { "Laiton",       new Flat { c = new Color(0.77f, 0.65f, 0.43f), metal = 1f, smooth = 0.62f } },
        { "TerreCuite",   new Flat { c = new Color(0.59f, 0.36f, 0.27f), metal = 0f, smooth = 0.2f } },
    };

    enum Pipeline { BuiltIn, URP, HDRP }

    static Pipeline Detect()
    {
        var rp = GraphicsSettings.currentRenderPipeline;
        if (rp == null) return Pipeline.BuiltIn;
        return rp.GetType().Name.Contains("HD") ? Pipeline.HDRP : Pipeline.URP;
    }

    [MenuItem("Tools/Paris 1890/Installer le pack")]
    public static void Install()
    {
        FixTextureImport();
        var pipe = Detect();
        var mats = new Dictionary<string, Material>();
        Directory.CreateDirectory(Root + "/Materials");
        foreach (var n in Textured) mats[n] = MakeTextured(n, pipe);
        foreach (var kv in Flats) mats[kv.Key] = MakeFlat(kv.Key, kv.Value, pipe);
        AssetDatabase.SaveAssets();
        Paris1890FX.CreateAssets();
        AssetDatabase.SaveAssets();
        RemapModels(mats);
        MakePrefabs(pipe, mats);
        Paris1890FX.CreatePrefabs();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[Paris 1890] Pack installé pour le pipeline {pipe} : {mats.Count} matériaux, prefabs dans {Root}/Prefabs");
    }

    static void FixTextureImport()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "/Textures" }))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            bool changed = false;
            if (path.EndsWith("_Normal.png") && ti.textureType != TextureImporterType.NormalMap)
            { ti.textureType = TextureImporterType.NormalMap; changed = true; }
            if (path.EndsWith("_MaskMap.png") && ti.sRGBTexture)
            { ti.sRGBTexture = false; changed = true; }
            if (ti.maxTextureSize < 2048) { ti.maxTextureSize = 2048; changed = true; }
            if (changed) ti.SaveAndReimport();
        }
    }

    static Shader ShaderFor(Pipeline p) => p switch
    {
        Pipeline.HDRP => Shader.Find("HDRP/Lit"),
        Pipeline.URP => Shader.Find("Universal Render Pipeline/Lit"),
        _ => Shader.Find("Standard"),
    };

    static Material GetOrCreate(string name, Pipeline p)
    {
        var path = $"{Root}/Materials/M_{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(ShaderFor(p)); AssetDatabase.CreateAsset(m, path); }
        else m.shader = ShaderFor(p);
        return m;
    }

    static Texture2D Tex(string n, string suffix) =>
        AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{n}_{suffix}.png");

    static Material MakeTextured(string n, Pipeline p)
    {
        var m = GetOrCreate(n, p);
        var bc = Tex(n, "BaseColor"); var nm = Tex(n, "Normal"); var mk = Tex(n, "MaskMap");
        switch (p)
        {
            case Pipeline.HDRP:
                m.SetTexture("_BaseColorMap", bc); m.SetColor("_BaseColor", Color.white);
                m.SetTexture("_NormalMap", nm); m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_MaskMap", mk); m.EnableKeyword("_MASKMAP");
                m.SetFloat("_MetallicRemapMax", 1f); m.SetFloat("_SmoothnessRemapMax", 1f);
                break;
            case Pipeline.URP:
                m.SetTexture("_BaseMap", bc); m.SetColor("_BaseColor", Color.white);
                m.SetTexture("_BumpMap", nm); m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_MetallicGlossMap", mk); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetTexture("_OcclusionMap", mk); m.EnableKeyword("_OCCLUSIONMAP");
                break;
            default:
                m.SetTexture("_MainTex", bc); m.SetColor("_Color", Color.white);
                m.SetTexture("_BumpMap", nm); m.EnableKeyword("_NORMALMAP");
                m.SetTexture("_MetallicGlossMap", mk); m.EnableKeyword("_METALLICGLOSSMAP");
                m.SetFloat("_GlossMapScale", 1f);
                m.SetTexture("_OcclusionMap", mk);
                break;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material MakeFlat(string n, Flat f, Pipeline p)
    {
        var m = GetOrCreate(n, p);
        bool hdrp = p == Pipeline.HDRP;
        m.SetColor(hdrp ? "_BaseColor" : p == Pipeline.URP ? "_BaseColor" : "_Color", f.c);
        m.SetFloat("_Metallic", f.metal);
        m.SetFloat(p == Pipeline.BuiltIn ? "_Glossiness" : "_Smoothness", f.smooth);
        if (f.emissionIntensity > 0)
        {
            var e = f.emission.linear * (hdrp ? f.emissionIntensity * 40f : f.emissionIntensity);
            if (hdrp) { m.SetColor("_EmissiveColor", e); m.SetColor("_EmissiveColorLDR", f.emission); }
            else { m.SetColor("_EmissionColor", e); m.EnableKeyword("_EMISSION"); }
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static IEnumerable<string> Models()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Root + "/Models" }))
            yield return AssetDatabase.GUIDToAssetPath(guid);
    }

    static void RemapModels(Dictionary<string, Material> mats)
    {
        foreach (var path in Models())
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.importCameras = false; mi.importLights = false;
            mi.addCollider = true; // MeshCollider : utile au gameplay et aux collisions de la pluie
            foreach (var kv in mats)
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), "M_" + kv.Key), kv.Value);
            mi.SaveAndReimport();
        }
    }

    static void MakePrefabs(Pipeline p, Dictionary<string, Material> mats)
    {
        Directory.CreateDirectory(Root + "/Prefabs");
        Directory.CreateDirectory(Root + "/Prefabs/Mouille");
        foreach (var path in Models())
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>())
            {
                if (!mr.gameObject.isStatic) GameObjectUtility.SetStaticEditorFlags(mr.gameObject,
                    StaticEditorFlags.ContributeGI | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic | StaticEditorFlags.BatchingStatic);
                // Une Point Light au centre de chaque lanterne (sous-maillage M_VerreLumiere), sauf sur les façades
                if (go.name.StartsWith("Facade")) continue;
                var mf = mr.GetComponent<MeshFilter>();
                var shared = mr.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i] == null || shared[i].name != "M_VerreLumiere") continue;
                    var mesh = mf.sharedMesh; var verts = mesh.vertices; var idx = mesh.GetIndices(i);
                    var c = Vector3.zero; foreach (var k in idx) c += verts[k]; c /= Mathf.Max(1, idx.Length);
                    var lgo = new GameObject("Lumiere_Gaz");
                    lgo.transform.SetParent(mr.transform, false);
                    lgo.transform.localPosition = c;
                    var l = lgo.AddComponent<Light>();
                    l.type = LightType.Point; l.color = new Color(1f, 0.62f, 0.32f); l.range = 9f;
                    l.intensity = p == Pipeline.BuiltIn ? 1.6f : p == Pipeline.URP ? 3f : 600f;
                    l.shadows = LightShadows.Soft; l.shadowNearPlane = 0.4f; // ignore les vitres de la lanterne
                    Paris1890FX.AddHalo(lgo.transform, 1.6f);
                }
            }
            PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/Prefabs/{model.name}.prefab");
            // variante sous la pluie : pierre et pavés mouillés
            bool wet = false;
            foreach (var mr in go.GetComponentsInChildren<MeshRenderer>())
            {
                var ms = mr.sharedMaterials;
                for (int i = 0; i < ms.Length; i++)
                {
                    if (ms[i] == mats["Pierre"]) { ms[i] = mats["PierreMouille"]; wet = true; }
                    else if (ms[i] == mats["Paves"]) { ms[i] = mats["PavesMouille"]; wet = true; }
                }
                mr.sharedMaterials = ms;
            }
            if (wet) PrefabUtility.SaveAsPrefabAsset(go, $"{Root}/Prefabs/Mouille/{model.name}_Mouille.prefab");
            Object.DestroyImmediate(go);
        }
    }
}
#endif
