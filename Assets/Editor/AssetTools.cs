using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Helpers for the Asset Store packs (NecroPOLY cemetery, MPL-50 shovel, Rusty Sword):
/// converts their URP materials to the Built-in Standard shader, and surveys prefabs (bounds + thumbnails).
/// </summary>
public static class AssetTools
{
    static readonly string[] PackFolders =
    {
        "Assets/EmaceArt", "Assets/Danvil", "Assets/Gruno Kromer Contents"
    };

    [MenuItem("Purificateur/Convert Pack Materials To Built-in")]
    public static void ConvertMaterials()
    {
        var std = Shader.Find("Standard");
        var stdSpec = Shader.Find("Standard (Specular setup)");
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material", PackFolders))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat) continue;
            string sh = mat.shader ? mat.shader.name : "";
            bool broken = sh.Contains("InternalErrorShader") || sh.Contains("Universal") || sh.StartsWith("Shader Graphs") || sh == "Unlit/Texture";
            if (!broken) continue;

            var so = new SerializedObject(mat);
            Texture baseMap = SavedTex(so, "_BaseMap") ?? SavedTex(so, "_MainTex");
            Texture bump = SavedTex(so, "_BumpMap");
            Texture spec = SavedTex(so, "_SpecGlossMap");
            Texture emisMap = SavedTex(so, "_EmissionMap");
            Color baseCol = SavedCol(so, "_BaseColor", SavedCol(so, "_Color", Color.white));
            Color emis = SavedCol(so, "_EmissionColor", Color.black);
            float surface = SavedFloat(so, "_Surface", 0f);
            float clip = SavedFloat(so, "_AlphaClip", 0f);
            float cutoff = SavedFloat(so, "_Cutoff", 0.5f);
            float smooth = SavedFloat(so, "_Smoothness", 0.3f);
            float metal = SavedFloat(so, "_Metallic", 0f);
            bool emissive = so.FindProperty("m_ValidKeywords") != null && KeywordOn(so, "_EMISSION");

            mat.shader = spec ? stdSpec : std;
            mat.SetTexture("_MainTex", baseMap);
            mat.SetColor("_Color", baseCol);
            mat.SetFloat("_Glossiness", Mathf.Min(smooth, 0.6f));
            mat.SetFloat("_Metallic", metal);
            if (bump) { mat.SetTexture("_BumpMap", bump); mat.EnableKeyword("_NORMALMAP"); }
            if (spec) { mat.SetTexture("_SpecGlossMap", spec); mat.EnableKeyword("_SPECGLOSSMAP"); }

            // Emission: pumpkins / red lights in the cemetery pack.
            if (emissive || path.Contains("Emiss"))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", emis.maxColorComponent > 0.01f ? emis : baseCol);
                if (emisMap) mat.SetTexture("_EmissionMap", emisMap); else if (baseMap) mat.SetTexture("_EmissionMap", baseMap);
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            }

            // Blend modes (Standard shader: 0 opaque, 1 cutout, 3 transparent).
            if (clip > 0.5f) SetMode(mat, 1, cutoff);
            else if (surface > 0.5f) SetMode(mat, 3, cutoff);
            else SetMode(mat, 0, cutoff);

            EditorUtility.SetDirty(mat);
            n++;
            Debug.Log("[AssetTools] converted " + path + " (" + sh + ") -> " + mat.shader.name);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[AssetTools] materials converted: " + n);
    }

    static void SetMode(Material m, int mode, float cutoff)
    {
        m.SetFloat("_Mode", mode);
        m.SetFloat("_Cutoff", cutoff);
        m.DisableKeyword("_ALPHATEST_ON"); m.DisableKeyword("_ALPHABLEND_ON"); m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        switch (mode)
        {
            case 0:
                m.SetOverrideTag("RenderType", "");
                m.SetInt("_SrcBlend", 1); m.SetInt("_DstBlend", 0); m.SetInt("_ZWrite", 1);
                m.renderQueue = -1;
                break;
            case 1:
                m.SetOverrideTag("RenderType", "TransparentCutout");
                m.SetInt("_SrcBlend", 1); m.SetInt("_DstBlend", 0); m.SetInt("_ZWrite", 1);
                m.EnableKeyword("_ALPHATEST_ON");
                m.renderQueue = 2450;
                break;
            default:
                m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", 1); m.SetInt("_DstBlend", 10); m.SetInt("_ZWrite", 0);
                m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = 3000;
                break;
        }
    }

    static SerializedProperty FindSaved(SerializedObject so, string arrayName, string key)
    {
        var arr = so.FindProperty("m_SavedProperties." + arrayName);
        if (arr == null) return null;
        for (int i = 0; i < arr.arraySize; i++)
        {
            var e = arr.GetArrayElementAtIndex(i);
            if (e.FindPropertyRelative("first").stringValue == key) return e.FindPropertyRelative("second");
        }
        return null;
    }
    static Texture SavedTex(SerializedObject so, string key)
    {
        var p = FindSaved(so, "m_TexEnvs", key);
        return p == null ? null : p.FindPropertyRelative("m_Texture").objectReferenceValue as Texture;
    }
    static Color SavedCol(SerializedObject so, string key, Color def)
    {
        var p = FindSaved(so, "m_Colors", key);
        return p == null ? def : p.colorValue;
    }
    static float SavedFloat(SerializedObject so, string key, float def)
    {
        var p = FindSaved(so, "m_Floats", key);
        return p == null ? def : p.floatValue;
    }
    static bool KeywordOn(SerializedObject so, string kw)
    {
        var arr = so.FindProperty("m_ValidKeywords");
        for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).stringValue == kw) return true;
        return false;
    }

    // ------------------------------------------------------------------ survey

    /// <summary>Logs bounds / colliders of every pack prefab and renders a thumbnail of each, plus views of the demo scene.</summary>
    public static void Survey()
    {
        ConvertMaterials();
        string outDir = System.Environment.GetEnvironmentVariable("PURIF_SURVEY_DIR");
        if (string.IsNullOrEmpty(outDir)) outDir = "D:/Claude/survey";
        Directory.CreateDirectory(outDir);
        var sb = new StringBuilder();

        // 1) Demo scene: list roots and render overview shots.
        foreach (var scenePath in new[] { "Assets/EmaceArt/NecroPOLY Dark Corners/Scenes/Necropoly free demo.unity" })
        {
            var scene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            sb.AppendLine("== Scene " + scenePath);
            var all = new Bounds(); bool init = false;
            foreach (var root in scene.GetRootGameObjects())
            {
                var b = BoundsOf(root);
                sb.AppendLine(string.Format("  root {0} pos {1} bounds c{2} s{3} children {4}", root.name, root.transform.position, b.center, b.size, root.transform.childCount));
                if (b.size.sqrMagnitude > 0.01f && b.size.magnitude < 2000f) { if (!init) { all = b; init = true; } else all.Encapsulate(b); }
            }
            sb.AppendLine("  total bounds c" + all.center + " s" + all.size);
            RenderView(outDir + "/demo_top.png", all.center + Vector3.up * (all.extents.magnitude * 1.6f), all.center, 50f, true);
            RenderView(outDir + "/demo_persp.png", all.center + new Vector3(all.extents.x * 0.9f, all.extents.magnitude * 0.6f, -all.extents.z * 1.1f), all.center, 55f, false);
        }

        // 2) Every prefab: bounds and thumbnail.
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.1f; sun.transform.rotation = Quaternion.Euler(45f, 30f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.55f, 0.55f, 0.6f);

        var prefabs = AssetDatabase.FindAssets("t:Prefab", PackFolders).Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).ToList();
        var thumbs = new List<string>();
        foreach (var path in prefabs)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            go.transform.position = Vector3.zero;
            var b = BoundsOf(go);
            int cols = go.GetComponentsInChildren<Collider>(true).Length;
            int rends = go.GetComponentsInChildren<Renderer>(true).Length;
            int tris = go.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh).Sum(f => f.sharedMesh.triangles.Length / 3);
            var mats = string.Join(",", go.GetComponentsInChildren<Renderer>(true).SelectMany(r => r.sharedMaterials).Where(m => m).Select(m => m.name).Distinct());
            sb.AppendLine(string.Format("PREFAB {0} | c{1} s{2} | renderers {3} colliders {4} tris {5} | mats {6}",
                path.Replace("Assets/EmaceArt/NecroPOLY Dark Corners/Prefabs/", ""), V(b.center), V(b.size), rends, cols, tris, mats));
            string name = Path.GetFileNameWithoutExtension(path);
            float r = Mathf.Max(b.extents.magnitude, 0.3f);
            Vector3 eye = b.center + new Vector3(1f, 0.8f, -1.2f).normalized * r * 2.6f;
            RenderView(outDir + "/p_" + name + ".png", eye, b.center, 40f, false, 256);
            thumbs.Add(name);
            Object.DestroyImmediate(go);
        }
        File.WriteAllText(outDir + "/survey.txt", sb.ToString());
        Debug.Log("[AssetTools] survey written to " + outDir);
    }

    static string V(Vector3 v) { return string.Format("({0:0.0},{1:0.0},{2:0.0})", v.x, v.y, v.z); }

    public static Bounds BoundsOf(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => !(r is ParticleSystemRenderer)).ToArray();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    public static void RenderView(string file, Vector3 eye, Vector3 target, float fov, bool ortho, int size = 1024)
    {
        var cgo = new GameObject("SurveyCam");
        var cam = cgo.AddComponent<Camera>();
        cam.transform.position = eye;
        cam.transform.LookAt(target, ortho ? Vector3.forward : Vector3.up);
        cam.fieldOfView = fov;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 5000f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.25f, 0.27f, 0.3f);
        if (ortho)
        {
            cam.orthographic = true;
            cam.orthographicSize = Vector3.Distance(eye, target) / 1.6f / 1.4f;
        }
        var rt = new RenderTexture(size, size, 24);
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
        tex.Apply();
        File.WriteAllBytes(file, tex.EncodeToPNG());
        RenderTexture.active = null;
        cam.targetTexture = null;
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(cgo);
    }
}

public static class ChunkViews
{
    public static void Render()
    {
        UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.intensity = 1.0f; sun.transform.rotation = Quaternion.Euler(50f, 30f, 0f);
        sun.shadows = LightShadows.Soft;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.55f);
        QualitySettings.shadowDistance = 400f;
        foreach (var guid in UnityEditor.AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/EmaceArt/NecroPOLY Dark Corners/Prefabs/NecroPOLY Chunks" }))
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            var go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path));
            foreach (var l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
            foreach (var lg in go.GetComponentsInChildren<LODGroup>(true)) lg.ForceLOD(0);
            var b = AssetTools.BoundsOf(go);
            string n = System.IO.Path.GetFileNameWithoutExtension(path);
            AssetTools.RenderView("D:/Claude/survey/c_" + n + "_top.png", b.center + Vector3.up * 300f, b.center, 30f, true);
            AssetTools.RenderView("D:/Claude/survey/c_" + n + "_persp.png", b.center + new Vector3(b.extents.x * 0.7f, b.extents.y + 30f, -b.extents.z * 1.3f), b.center, 55f, false);
            // colliders summary
            var cols = go.GetComponentsInChildren<Collider>(true);
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(n + " bounds " + b.center + " " + b.size + " colliders " + cols.Length);
            var types = new System.Collections.Generic.Dictionary<string, int>();
            foreach (var c in cols) { string k = c.GetType().Name + (c is MeshCollider mc && mc.sharedMesh ? ":" + mc.sharedMesh.name : ""); types[k] = types.ContainsKey(k) ? types[k] + 1 : 1; }
            foreach (var kv in types) sb.AppendLine("   " + kv.Value + "x " + kv.Key);
            System.IO.File.AppendAllText("D:/Claude/survey/chunks.txt", sb.ToString());
            Object.DestroyImmediate(go);
        }
    }
}

