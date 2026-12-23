using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Cemetery dressing of the arena (Lies of P mood): every greybox cube keeps its transform and collider,
/// only its renderer is switched off. A detailed visual is added in its place, at the same position,
/// rotation and size: carved stone walls with pilasters and mouldings, pillars with bands and panels,
/// cornices with dentils, zinc and slate roofs, plank woodwork, wrought-iron bars with spear finials,
/// rocks, and real props (headstones, crosses, chest tombs, coffins, rose window) fitted to the boxes.
/// Protrusions stay small (a few centimetres) so wall-run, climbing and readability do not change.
/// Called once by ArenaBuilder.BuildScene, before ArenaAmbiance.Apply.
/// </summary>
public static class ArenaDresser
{
    const string Root = "Assets/Cimetiere/";
    const string ParisMats = "Assets/Paris1890/Materials/";
    /// Props are modelled with their front towards Blender -Y, i.e. +Z once imported; the boxes face -Z.
    const float FrontYaw = 180f;

    static readonly Dictionary<string, Material> M = new Dictionary<string, Material>();
    static readonly Dictionary<string, float> TileOf = new Dictionary<string, float>
    {
        { "Crypte", 2f }, { "Sombre", 2f }, { "Mousse", 2f }, { "Marbre", 1.2f },
        { "Pierre", 2f }, { "Fonte", 0.6f }, { "Zinc", 2f }, { "Bois", 1f },
    };
    static readonly Dictionary<string, Mesh> cache = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
    static int dressed, props, kept;
    static readonly List<Transform> strip = new List<Transform>();

    [MenuItem("Purificateur/Habiller l'arene (cimetiere)")]
    static void DressOpenScene()
    {
        var env = GameObject.Find("Arene");
        if (env) Dress(env.transform); else Debug.LogWarning("[ArenaDresser] no 'Arene' root in the open scene");
    }

    public static void Dress(Transform envRoot)
    {
        if (!LoadAssets()) { Debug.LogWarning("[ArenaDresser] Assets/Cimetiere missing, arena left as greybox"); return; }
        cache.Clear();
        dressed = props = kept = 0;
        strip.Clear();
        var done = new HashSet<Transform>();

        // Graves first: each group of cubes becomes one prop.
        var graves = new List<Transform>();
        foreach (var t in envRoot.GetComponentsInChildren<Transform>(true)) if (t.name == "Tombe") graves.Add(t);
        foreach (var g in graves) Grave(g, done);

        var cubes = new List<MeshFilter>();
        foreach (var mf in envRoot.GetComponentsInChildren<MeshFilter>(true))
            if (mf.sharedMesh && mf.sharedMesh.name == "Cube" && !done.Contains(mf.transform)) cubes.Add(mf);
        foreach (var mf in cubes) DressCube(mf.transform);

        // Retour d'Antoine : plus aucun rendu de placeholder sous les assets (clignotements). Seul le collider reste.
        foreach (var t in strip)
        {
            if (!t) continue;
            var mr = t.GetComponent<MeshRenderer>(); if (mr) Object.DestroyImmediate(mr);
            var f = t.GetComponent<MeshFilter>(); if (f) Object.DestroyImmediate(f);
        }

        Debug.Log("[ArenaDresser] dressed " + dressed + " blocks, " + props + " props, " + kept + " left as is, " + cache.Count + " unique meshes");
    }

    // ================================================================ assets

    static bool LoadAssets()
    {
        if (!AssetDatabase.IsValidFolder(Root + "Textures")) return false;
        FixTextureImports();
        M.Clear();
        M["Crypte"] = TexMat("PierreCrypte");
        M["Sombre"] = TexMat("PierreSombre");
        M["Mousse"] = TexMat("PierreMousse");
        M["Marbre"] = TexMat("Marbre");
        foreach (var n in new[] { "Pierre", "Fonte", "Zinc", "Bois", "Laiton", "VerreLumiere", "Verre", "TerreCuite", "Menuiserie" })
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(ParisMats + "M_" + n + ".mat");
            M[n] = m ? m : M["Sombre"];
        }
        models.Clear();
        foreach (var n in new[] { "Stele_Ronde", "Stele_Gothique", "Croix_Pierre", "Croix_Fonte", "Tombeau_Coffre", "Dalle_Tombe", "Cercueil", "Rosace", "Urne_Funeraire", "Pique_Fonte" })
            models[n] = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Models/" + n + ".fbx");
        return M["Crypte"] != null;
    }

    static void FixTextureImports()
    {
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root + "Textures" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            var ti = AssetImporter.GetAtPath(p) as TextureImporter;
            if (!ti) continue;
            bool normal = p.EndsWith("_Normal.png"), mask = p.EndsWith("_MaskMap.png");
            bool dirty = false;
            if (normal && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (mask && ti.sRGBTexture) { ti.sRGBTexture = false; dirty = true; }
            if (ti.anisoLevel < 4) { ti.anisoLevel = 4; dirty = true; }
            if (dirty) ti.SaveAndReimport();
        }
    }

    static Material TexMat(string n)
    {
        var bc = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + n + "_BaseColor.png");
        if (!bc) return null;
        string path = Root + "Materials/M_" + n + ".mat";
        if (!AssetDatabase.IsValidFolder(Root + "Materials")) AssetDatabase.CreateFolder(Root.TrimEnd('/'), "Materials");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(Shader.Find("Standard")); AssetDatabase.CreateAsset(m, path); }
        m.shader = Shader.Find("Standard");
        var nm = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + n + "_Normal.png");
        var mk = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + n + "_MaskMap.png");
        m.SetColor("_Color", Color.white);
        m.SetTexture("_MainTex", bc);
        m.SetTexture("_BumpMap", nm); m.SetFloat("_BumpScale", 1.2f); m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", mk); m.SetFloat("_GlossMapScale", 0.85f); m.EnableKeyword("_METALLICGLOSSMAP");
        m.SetTexture("_OcclusionMap", mk); m.SetFloat("_OcclusionStrength", 1f);
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static string StoneKey(string mat)
    {
        switch (mat)
        {
            case "stone": return "Crypte";
            case "stoneDark": return "Sombre";
            case "moss": return "Mousse";
            case "stoneLight": return "Marbre";
            default: return null;
        }
    }

    // ================================================================ graves

    static void Grave(Transform g, HashSet<Transform> done)
    {
        Transform stele = g.Find("Stele"), steleTop = g.Find("Stele_Haut"), dalle = g.Find("Dalle");
        Transform cv = g.Find("Croix_V"), ch = g.Find("Croix_H"), tertre = g.Find("Tertre");
        Transform coffre = g.Find("Coffre"), dessus = g.Find("Coffre_Dessus");
        int h = Hash(g.position);
        if (stele)
        {
            Fit(h % 2 == 0 ? "Stele_Ronde" : "Stele_Gothique", g, Union(stele, steleTop), FitMode.XYDepthAvg, FrontYaw);
            Hide(stele, done); Hide(steleTop, done);
            if (dalle) { Fit("Dalle_Tombe", g, Union(dalle), FitMode.All, FrontYaw); Hide(dalle, done); }
        }
        else if (cv)
        {
            bool iron = MatName(cv) == "iron";
            Fit(iron ? "Croix_Fonte" : "Croix_Pierre", g, Union(cv, ch), FitMode.XYDepthAvg, FrontYaw);
            Hide(cv, done); Hide(ch, done);
            if (tertre) { Visual(tertre, "Tertre", Mound, "Mousse"); done.Add(tertre); }
        }
        else if (coffre)
        {
            Fit("Tombeau_Coffre", g, Union(coffre, dessus), FitMode.All, FrontYaw);
            Hide(coffre, done); Hide(dessus, done);
        }
    }

    static void Hide(Transform t, HashSet<Transform> done)
    {
        if (!t) return;
        var r = t.GetComponent<MeshRenderer>();
        if (r) r.enabled = false;
        done.Add(t);
        strip.Add(t);
    }

    struct OBox { public Vector3 center; public Quaternion rot; public Vector3 size; }

    /// Oriented bounds of one or two cubes, in the frame of the first.
    static OBox Union(Transform a, Transform b = null)
    {
        var q = a.rotation;
        var inv = Quaternion.Inverse(q);
        Vector3 min = Vector3.positiveInfinity, max = Vector3.negativeInfinity;
        foreach (var t in new[] { a, b })
        {
            if (!t) continue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f);
                var p = inv * (t.TransformPoint(c) - a.position);
                min = Vector3.Min(min, p); max = Vector3.Max(max, p);
            }
        }
        return new OBox { center = a.position + q * ((min + max) * 0.5f), rot = q, size = max - min };
    }

    enum FitMode { All, XYDepthAvg }

    /// Instantiates a cemetery model so that its bounds fill the oriented box (base on the box bottom).
    static GameObject Fit(string model, Transform parent, OBox box, FitMode mode, float yaw)
    {
        if (!models.TryGetValue(model, out var prefab) || !prefab) return null;
        var pivot = new GameObject(model).transform;
        var turn = new GameObject("Orientation").transform;
        turn.SetParent(pivot, false);
        turn.localRotation = Quaternion.Euler(0f, yaw, 0f);
        var inst = (GameObject)Object.Instantiate(prefab);
        inst.name = model + "_Mesh";
        inst.transform.SetParent(turn, false);
        foreach (var an in inst.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(an);
        Remap(inst);

        var b = new Bounds();
        bool first = true;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
        }
        if (first) { Object.DestroyImmediate(pivot.gameObject); return null; }
        inst.transform.position -= new Vector3(b.center.x, b.min.y, b.center.z);

        Vector3 s = new Vector3(box.size.x / Mathf.Max(b.size.x, 1e-3f), box.size.y / Mathf.Max(b.size.y, 1e-3f), box.size.z / Mathf.Max(b.size.z, 1e-3f));
        if (mode == FitMode.XYDepthAvg) s.z = Mathf.Clamp(s.z, 0.75f * Mathf.Min(s.x, s.y), (s.x + s.y) * 0.5f);
        pivot.localScale = s;
        pivot.rotation = box.rot;
        pivot.position = box.center - box.rot * new Vector3(0f, box.size.y * 0.5f, 0f);
        pivot.SetParent(parent, true);
        foreach (var c in pivot.GetComponentsInChildren<Transform>(true)) c.gameObject.layer = parent.gameObject.layer;
        Static(pivot.gameObject, true);
        props++;
        return pivot.gameObject;
    }

    static void Remap(GameObject inst)
    {
        string[] order = { "PierreCrypte", "PierreSombre", "PierreMousse", "Marbre", "VerreLumiere", "Verre", "Fonte", "Laiton", "Bois", "Zinc", "TerreCuite", "Menuiserie", "Pierre" };
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
        {
            var ms = r.sharedMaterials;
            for (int i = 0; i < ms.Length; i++)
            {
                if (!ms[i]) continue;
                foreach (var k in order)
                    if (ms[i].name.Contains(k))
                    {
                        string key = k == "PierreCrypte" ? "Crypte" : k == "PierreSombre" ? "Sombre" : k == "PierreMousse" ? "Mousse" : k;
                        if (M.TryGetValue(key, out var m) && m) ms[i] = m;
                        break;
                    }
            }
            r.sharedMaterials = ms;
            r.shadowCastingMode = ShadowCastingMode.On;
        }
    }

    // ================================================================ cubes

    static string MatName(Transform t)
    {
        var r = t.GetComponent<MeshRenderer>();
        return r && r.sharedMaterial ? r.sharedMaterial.name : "";
    }

    static void DressCube(Transform t)
    {
        var r = t.GetComponent<MeshRenderer>();
        if (!r || !r.enabled) return;
        string mat = MatName(t), n = t.name;
        Vector3 s = t.lossyScale;
        float L = Mathf.Max(s.x, s.z), T = Mathf.Min(s.x, s.z), H = s.y;
        string sk = StoneKey(mat);

        if (mat == "windowLit" && n.Contains("Rosace"))
        {
            Fit("Rosace", t.parent, Union(t), FitMode.XYDepthAvg, FrontYaw);
            r.enabled = false; strip.Add(t);
            return;
        }
        if (mat == "wood" && n.StartsWith("Cercueil"))
        {
            Fit("Cercueil", t.parent, Union(t), FitMode.All, FrontYaw);
            r.enabled = false; strip.Add(t);
            return;
        }
        if (mat == "wood") { Visual(t, "Planches", Planks, "Bois"); return; }
        if (mat == "zinc") { Visual(t, "Toit_Zinc", ZincRoof, "Zinc"); return; }
        if (mat == "roofRed") { Visual(t, "Toit_Ardoise", SlateRoof, "Sombre"); return; }
        if (mat == "iron")
        {
            if (n.StartsWith("Roue")) Visual(t, "Roue", Wheel, "Fonte");
            else if (H > 4f * L) Visual(t, "Barreau", n.Contains("Grille") ? (Gen)BarFinial : Bar, "Fonte");
            else if (T < 0.15f && H > 1f && L > 1f) Visual(t, "Grille", Gate, "Fonte");
            else if (Mathf.Max(L, H) > 6f * Mathf.Min(T, H)) Visual(t, "Barre", Bar, "Fonte");
            else Visual(t, "Fonte", Block, "Fonte");
            return;
        }
        if (sk == null) { kept++; return; }

        bool hasCap = t.parent && t.parent.Find(n + "_Chaperon");
        bool hasSocle = t.parent && t.parent.Find(n + "_Socle");
        Gen gen;
        if (n.EndsWith("_Chaperon")) gen = Coping;
        else if (n.EndsWith("_Socle")) gen = Plinth;
        else if (n.EndsWith("_Base") || n.StartsWith("Base_")) gen = Base;
        else if (n.Contains("Chapiteau") || n.Contains("Corniche")) gen = Capital;
        else if (n.StartsWith("Debris") || n.StartsWith("Ange")) gen = Rock;
        else if (n.StartsWith("Eboulis")) gen = Rubble;
        else if (n.StartsWith("Obelisque")) gen = Obelisk;
        else if (H >= 1.6f * L && L <= 3.6f) gen = Pillar;
        else if (T < 1.7f && L >= 2.2f * T && H >= 0.8f) gen = (b, w, d, h, k) => Wall(b, w, d, h, k, !hasCap, !hasSocle);
        else if (H < 1.3f && L >= 2f * H) gen = Lintel;
        else gen = Block;
        string key = gen == Rock || gen == Rubble ? n + Hash(t.position) : (hasCap ? "c" : "") + (hasSocle ? "s" : "");
        Visual(t, n, gen, sk, key);
    }

    delegate void Gen(MB b, float sx, float sy, float sz, string mat);

    /// Hides the cube renderer and adds the generated visual as a child that cancels the cube's scale.
    static void Visual(Transform t, string label, Gen gen, string mat, string variant = "")
    {
        var r = t.GetComponent<MeshRenderer>();
        Vector3 s = t.lossyScale;
        string key = label.Split('_')[0] + gen.Method.Name + mat + variant + "|" + Q(s.x) + "x" + Q(s.y) + "x" + Q(s.z);
        if (!cache.TryGetValue(key, out var mesh))
        {
            var b = new MB(key.GetHashCode());
            gen(b, s.x, s.y, s.z, mat);
            mesh = b.Build("Deco_" + label);
            cache[key] = mesh;
        }
        var go = new GameObject(t.name + "_Deco");
        go.transform.SetParent(t, false);
        go.transform.localScale = new Vector3(1f / t.localScale.x, 1f / t.localScale.y, 1f / t.localScale.z);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        var mats = new Material[mesh.subMeshCount];
        for (int i = 0; i < mats.Length; i++) mats[i] = M.TryGetValue(MB.MatOf(mesh, i), out var m) && m ? m : M["Sombre"];
        mr.sharedMaterials = mats;
        mr.shadowCastingMode = r.shadowCastingMode;
        go.layer = t.gameObject.layer;
        Static(go, false);
        r.enabled = false;
        strip.Add(t);
        dressed++;
    }

    static string Q(float v) => Mathf.RoundToInt(v * 100f).ToString();
    static int Hash(Vector3 p) => Mathf.Abs(Mathf.RoundToInt(p.x * 73.1f) * 7919 + Mathf.RoundToInt(p.z * 37.7f) * 104729 + Mathf.RoundToInt(p.y * 11f));

    static void Static(GameObject go, bool children)
    {
        if (!children) { GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic); return; }
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
    }

    static string Trim(string sk) => sk == "Crypte" ? "Sombre" : sk == "Sombre" ? "Crypte" : sk == "Mousse" ? "Sombre" : "Crypte";

    // ================================================================ generators (sizes in metres, box centred on origin)

    /// Crypt wall: plinth, framed bays between pilasters, string course and top band.
    static void Wall(MB b, float sx, float sy, float sz, string mat, bool topBand, bool plinth)
    {
        bool swap = sz > sx;
        b.Swap = swap;
        float hu = (swap ? sz : sx) / 2f, hw = (swap ? sx : sz) / 2f, hy = sy / 2f;
        string tr = Trim(mat);
        const float e = 0.004f; // bands overhang the ends a little: no coplanar faces (z-fighting)
        b.Box(-hu, -hy, -hw, hu, topBand ? hy - 0.01f : hy, hw, mat);
        float p = Mathf.Min(0.45f, sy * 0.18f);
        if (plinth)
        {
            b.Box(-hu - e, -hy, -hw - 0.05f, hu + e, -hy + p, hw + 0.05f, "Mousse");
            b.Slope(-hu - e, hu + e, -hy + p, 0.05f, hw, 0.05f, "Mousse");
        }
        float course = sy >= 1.6f ? hy - Mathf.Min(0.55f, sy * 0.12f) : hy;
        if (sy >= 1.6f)
        {
            b.Box(-hu - e, course, -hw - 0.04f, hu + e, course + 0.14f, hw + 0.04f, tr);
            b.SlopeDown(-hu - e, hu + e, course, 0.06f, hw, 0.04f, tr);
        }
        if (topBand) b.Box(-hu - e, hy - 0.12f, -hw - 0.03f, hu + e, hy, hw + 0.03f, tr);
        if (2f * hu >= 2.4f && sy >= 1.6f)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(2f * hu / 3f));
            float bay = 2f * hu / n, y0 = -hy + p, y1 = course - 0.06f;
            for (int i = 0; i <= n; i++)
            {
                float u = Mathf.Clamp(-hu + i * bay, -hu + 0.24f, hu - 0.24f);
                foreach (float f in new[] { -1f, 1f })
                    b.Box(u - 0.22f, y0, f > 0 ? hw : -hw - 0.05f, u + 0.22f, y1, f > 0 ? hw + 0.05f : -hw, tr);
            }
            float fy0 = y0 + 0.35f, fy1 = y1 - 0.3f;
            if (fy1 - fy0 > 0.6f)
                for (int i = 0; i < n; i++)
                {
                    float u0 = -hu + i * bay + 0.5f, u1 = -hu + (i + 1) * bay - 0.5f;
                    if (u1 - u0 < 0.4f) continue;
                    foreach (float f in new[] { -1f, 1f }) b.Frame(u0, fy0, u1, fy1, f * hw, f, 0.07f, 0.022f, tr);
                }
        }
        b.Swap = false;
    }

    /// Low plinth band of a crypt wall (wider than the wall): bevelled top.
    static void Plinth(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        b.Frustum(0f, 0f, hx, hz, hx, hz, -hy, hy - 0.08f, 0f, 0f, mat, false, false);
        b.Frustum(0f, 0f, hx, hz, hx - 0.04f, hz - 0.04f, hy - 0.08f, hy, 0f, 0f, mat, true, false);
    }

    /// Wall coping: drip edge, sloped sides, slim top.
    static void Coping(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        b.Frustum(0f, 0f, hx - 0.02f, hz - 0.02f, hx, hz, -hy, -hy + 0.09f, 0.02f, 0.02f, mat, false, true);
        b.Frustum(0f, 0f, hx, hz, hx - 0.06f, hz - 0.06f, -hy + 0.09f, hy - 0.04f, 0.02f, 0.02f, mat, false, false);
        b.Frustum(0f, 0f, hx - 0.06f, hz - 0.06f, hx - 0.07f, hz - 0.07f, hy - 0.04f, hy, 0.02f, 0.02f, mat, true, false);
    }

    /// Pillar: chamfered shaft set slightly in, bands at foot, head and middle, sunken panels between.
    static void Pillar(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f, i = 0.05f;
        string tr = Trim(mat);
        float c = Mathf.Min(hx, hz) * 0.12f;
        b.Frustum(0f, 0f, hx - i, hz - i, hx - i, hz - i, -hy + 0.4f, hy - 0.28f, c, c, mat, false, false);
        b.Frustum(0f, 0f, hx, hz, hx, hz, -hy, -hy + 0.4f, c * 0.5f, c * 0.5f, tr, true, false);
        b.Frustum(0f, 0f, hx, hz, hx - i, hz - i, -hy + 0.4f, -hy + 0.5f, c * 0.5f, c, tr, false, false);
        b.Frustum(0f, 0f, hx - i, hz - i, hx, hz, hy - 0.4f, hy - 0.28f, c, c * 0.5f, tr, false, false);
        b.Frustum(0f, 0f, hx, hz, hx, hz, hy - 0.28f, hy, c * 0.5f, c * 0.5f, tr, true, false);
        float y0 = -hy + 0.75f, y1 = hy - 0.65f;
        if (sy > 5f)
        {
            b.Frustum(0f, 0f, hx - 0.01f, hz - 0.01f, hx - 0.01f, hz - 0.01f, -0.12f, 0.12f, c * 0.6f, c * 0.6f, tr, true, true);
            PillarPanels(b, hx - i, hz - i, y0, -0.4f, tr);
            PillarPanels(b, hx - i, hz - i, 0.4f, y1, tr);
        }
        else if (y1 - y0 > 1f) PillarPanels(b, hx - i, hz - i, y0, y1, tr);
    }

    static void PillarPanels(MB b, float hx, float hz, float y0, float y1, string tr)
    {
        if (y1 - y0 < 0.8f) return;
        b.Frame(-hx + 0.25f, y0, hx - 0.25f, y1, -hz, -1f, 0.07f, 0.035f, tr);
        b.Frame(-hx + 0.25f, y0, hx - 0.25f, y1, hz, 1f, 0.07f, 0.035f, tr);
        b.Swap = true;
        b.Frame(-hz + 0.25f, y0, hz - 0.25f, y1, -hx, -1f, 0.07f, 0.035f, tr);
        b.Frame(-hz + 0.25f, y0, hz - 0.25f, y1, hx, 1f, 0.07f, 0.035f, tr);
        b.Swap = false;
    }

    static void Obelisk(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        string tr = Trim(mat);
        b.Frustum(0f, 0f, hx, hz, hx, hz, -hy, -hy + 0.5f, 0.04f, 0.04f, tr, true, false);
        b.Frustum(0f, 0f, hx, hz, hx - 0.08f, hz - 0.08f, -hy + 0.5f, -hy + 0.62f, 0.04f, 0.08f, tr, false, false);
        b.Frustum(0f, 0f, hx - 0.08f, hz - 0.08f, hx * 0.84f, hz * 0.84f, -hy + 0.62f, hy - 0.15f, 0.08f, 0.06f, mat, false, false);
        b.Frustum(0f, 0f, hx * 0.84f + 0.04f, hz * 0.84f + 0.04f, hx * 0.84f + 0.04f, hz * 0.84f + 0.04f, hy - 0.15f, hy, 0.04f, 0.04f, tr, true, false);
        if (sy > 3f) b.Frame(-hx * 0.5f, -hy + 1f, hx * 0.5f, -hy + 1.9f, -(hz - 0.08f) + 0.01f, -1f, 0.06f, 0.03f, "Marbre");
    }

    static void Base(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        b.Frustum(0f, 0f, hx, hz, hx, hz, -hy, -hy + sy * 0.4f, 0.03f, 0.03f, mat, false, true);
        b.Frustum(0f, 0f, hx, hz, hx - 0.06f, hz - 0.06f, -hy + sy * 0.4f, -hy + sy * 0.55f, 0.03f, 0.05f, mat, false, false);
        b.Frustum(0f, 0f, hx - 0.06f, hz - 0.06f, hx - 0.06f, hz - 0.06f, -hy + sy * 0.55f, hy - 0.08f, 0.05f, 0.05f, mat, false, false);
        b.Frustum(0f, 0f, hx - 0.06f, hz - 0.06f, hx - 0.16f, hz - 0.16f, hy - 0.08f, hy, 0.05f, 0.05f, mat, true, false);
    }

    /// Capital / cornice slab: neck, cavetto flare, abacus.
    static void Capital(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        float d = Mathf.Min(0.25f, Mathf.Min(hx, hz) * 0.2f);
        b.Frustum(0f, 0f, hx - d, hz - d, hx - d, hz - d, -hy, -hy + sy * 0.2f, 0.03f, 0.03f, mat, false, true);
        b.Frustum(0f, 0f, hx - d, hz - d, hx - d * 0.45f, hz - d * 0.45f, -hy + sy * 0.2f, -hy + sy * 0.45f, 0.03f, 0.03f, mat, false, false);
        b.Frustum(0f, 0f, hx - d * 0.45f, hz - d * 0.45f, hx, hz, -hy + sy * 0.45f, -hy + sy * 0.62f, 0.03f, 0.02f, mat, false, false);
        b.Frustum(0f, 0f, hx, hz, hx, hz, -hy + sy * 0.62f, hy, 0.02f, 0.02f, mat, true, false);
    }

    /// Lintel, gallery deck, arch beam: lower moulding, cornice with dentils.
    static void Lintel(MB b, float sx, float sy, float sz, string mat)
    {
        bool swap = sz > sx;
        b.Swap = swap;
        float hu = (swap ? sz : sx) / 2f, hw = (swap ? sx : sz) / 2f, hy = sy / 2f;
        string tr = Trim(mat);
        const float e = 0.004f;
        b.Box(-hu, -hy + 0.01f, -hw, hu, hy - 0.01f, hw, mat);
        if (sy >= 0.4f)
        {
            b.Box(-hu - e, -hy, -hw - 0.03f, hu + e, -hy + 0.09f, hw + 0.03f, tr);
            float top = Mathf.Min(0.16f, sy * 0.25f);
            b.Box(-hu - e, hy - top, -hw - 0.06f, hu + e, hy, hw + 0.06f, tr);
            b.SlopeDown(-hu - e, hu + e, hy - top, 0.05f, hw, 0.06f, tr);
            if (sy >= 0.6f)
            {
                float dy1 = hy - top - 0.05f, dy0 = dy1 - 0.12f;
                for (float u = -hu + 0.2f; u < hu - 0.12f; u += 0.3f)
                    foreach (float f in new[] { -1f, 1f })
                        b.Box(u, dy0, f > 0 ? hw : -hw - 0.05f, u + 0.12f, dy1, f > 0 ? hw + 0.05f : -hw, tr);
            }
        }
        else
        {
            b.Box(-hu - e, hy - 0.06f, -hw - 0.03f, hu + e, hy, hw + 0.03f, tr);
            b.Box(-hu - e, -hy, -hw - 0.01f, hu + e, -hy + 0.01f, hw + 0.01f, mat);
        }
        b.Swap = false;
    }

    /// Generic stone block (socle, standing sarcophagus): chamfered, plinth and top band.
    static void Block(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        float c = Mathf.Min(0.06f, Mathf.Min(hx, Mathf.Min(hy, hz)) * 0.3f);
        string tr = mat == "Fonte" ? "Fonte" : Trim(mat);
        float band = Mathf.Min(0.2f, sy * 0.15f);
        bool bands = sy > 0.6f;
        b.Frustum(0f, 0f, hx - 0.03f, hz - 0.03f, hx - 0.03f, hz - 0.03f, bands ? -hy + band : -hy, bands ? hy - band * 0.7f : hy, c, c, mat, !bands, !bands);
        if (bands)
        {
            b.Frustum(0f, 0f, hx, hz, hx, hz, -hy, -hy + band, c * 0.5f, c * 0.5f, tr, true, true);
            b.Frustum(0f, 0f, hx, hz, hx, hz, hy - band * 0.7f, hy, c * 0.5f, c * 0.5f, tr, true, true);
        }
    }

    /// Broken stone, statue fragment: irregular bevelled lump within the box.
    static void Rock(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        float c = Mathf.Min(hx, hz) * 0.35f;
        int start = b.VertexCount;
        b.Frustum(0f, 0f, hx * 0.92f, hz * 0.92f, hx, hz, -hy, -hy * 0.1f, c, c * 0.8f, mat, false, true);
        b.Frustum(0f, 0f, hx, hz, hx * 0.62f, hz * 0.7f, -hy * 0.1f, hy, c * 0.8f, c * 0.5f, mat, true, false);
        b.Jitter(start, new Vector3(hx, hy, hz) * 0.12f, -hy);
    }

    /// Rubble steps (climbable): stacked squared blocks, slightly displaced, flat top kept.
    static void Rubble(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        int n = Mathf.Max(1, Mathf.RoundToInt(sy / 0.9f));
        float h = sy / n;
        for (int i = 0; i < n; i++)
        {
            float y0 = -hy + i * h, y1 = y0 + h;
            float ox = (b.Rand() - 0.5f) * 0.08f, oz = (b.Rand() - 0.5f) * 0.08f;
            float k = i == n - 1 ? 0.02f : 0.04f + b.Rand() * 0.05f;
            string m = b.Rand() < 0.3f ? "Mousse" : mat;
            b.Frustum(ox, oz, hx - k, hz - k, hx - k - 0.03f, hz - k - 0.03f, y0, y1, 0.07f, 0.09f, m, true, i == 0);
        }
    }

    static void Mound(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        int start = b.VertexCount;
        b.Frustum(0f, 0f, hx, hz, hx * 0.72f, hz * 0.85f, -hy, hy, Mathf.Min(hx, hz) * 0.5f, Mathf.Min(hx, hz) * 0.4f, mat, true, false);
        b.Jitter(start, new Vector3(0.04f, 0.03f, 0.04f), -hy);
    }

    /// Woodwork: planks along the longest axis, with a dark core between them and iron straps near the ends.
    static void Planks(MB b, float sx, float sy, float sz, string mat)
    {
        Vector3 s = new Vector3(sx, sy, sz);
        int a = s.x >= s.y && s.x >= s.z ? 0 : (s.y >= s.z ? 1 : 2);
        int pb = (a + 1) % 3, pc = (a + 2) % 3;
        if (s[pc] > s[pb]) { int tmp = pb; pb = pc; pc = tmp; }
        Vector3 h = s * 0.5f;
        b.BoxV(-h + Vector3.one * 0.03f, h - Vector3.one * 0.03f, "Sombre");
        int n = Mathf.Max(2, Mathf.RoundToInt(s[pb] / 0.22f));
        float w = s[pb] / n;
        for (int i = 0; i < n; i++)
        {
            Vector3 mn = -h, mx = h;
            mn[pb] = -h[pb] + i * w + 0.008f; mx[pb] = -h[pb] + (i + 1) * w - 0.008f;
            float dc = b.Rand() * 0.015f;
            mn[pc] += dc; mx[pc] -= dc;
            mn[a] += b.Rand() * 0.02f; mx[a] -= b.Rand() * 0.02f;
            b.BoxV(mn, mx, mat);
        }
        foreach (float f in new[] { -1f, 1f })
        {
            Vector3 mn = -h - Vector3.one * 0.012f, mx = h + Vector3.one * 0.012f;
            float c = f * (h[a] - Mathf.Min(0.25f, s[a] * 0.12f));
            mn[a] = c - 0.04f; mx[a] = c + 0.04f;
            b.BoxV(mn, mx, "Fonte");
        }
    }

    /// Zinc roof slab: standing seams across the slope, a ridge roll and a dark fascia.
    static void ZincRoof(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        b.Box(-hx, -hy, -hz, hx, hy - 0.07f, hz, "Sombre");
        b.Box(-hx - 0.02f, hy - 0.06f, -hz - 0.02f, hx + 0.02f, hy, hz + 0.02f, mat);
        for (float x = -hx + 0.25f; x < hx; x += 0.5f) b.Box(x - 0.015f, hy, -hz, x + 0.015f, hy + 0.035f, hz, mat);
        b.Box(-hx, hy, -0.06f, hx, hy + 0.06f, 0.06f, mat);
    }

    /// Low hipped slate roof on a tower: eave slab then sloped courses (flat top kept for landing).
    static void SlateRoof(MB b, float sx, float sy, float sz, string mat)
    {
        float hx = sx / 2f, hy = sy / 2f, hz = sz / 2f;
        float eave = Mathf.Min(0.25f, sy * 0.35f);
        b.Frustum(0f, 0f, hx, hz, hx, hz, -hy, -hy + eave, 0f, 0f, "Crypte", false, true);
        int n = 4;
        float h = (sy - eave) / n, inset = Mathf.Min(0.45f, Mathf.Min(hx, hz) * 0.25f);
        for (int i = 0; i < n; i++)
        {
            float k0 = inset * i / n, k1 = inset * (i + 1) / n;
            b.Frustum(0f, 0f, hx - k0 + 0.03f, hz - k0 + 0.03f, hx - k1, hz - k1, -hy + eave + i * h, -hy + eave + (i + 1) * h, 0f, 0f, mat, i == n - 1, i == 0);
        }
    }

    static void Bar(MB b, float sx, float sy, float sz, string mat)
    {
        Vector3 s = new Vector3(sx, sy, sz);
        int a = s.x >= s.y && s.x >= s.z ? 0 : (s.y >= s.z ? 1 : 2);
        b.Axis = a;
        float r = Mathf.Min(s[(a + 1) % 3], s[(a + 2) % 3]) * 0.45f;
        b.Frustum(0f, 0f, r, r, r, r, -s[a] / 2f, s[a] / 2f, r * 0.4f, r * 0.4f, mat, true, true);
        b.Axis = 1;
    }

    /// Fence bar with a collar and a spear finial (inside the box top).
    static void BarFinial(MB b, float sx, float sy, float sz, string mat)
    {
        float hy = sy / 2f, r = Mathf.Min(sx, sz) * 0.42f;
        b.Frustum(0f, 0f, r, r, r, r, -hy, hy - 0.16f, r * 0.4f, r * 0.4f, mat, false, true);
        b.Frustum(0f, 0f, r * 1.6f, r * 1.6f, r * 1.6f, r * 1.6f, hy - 0.16f, hy - 0.12f, r * 0.6f, r * 0.6f, mat, true, true);
        b.Frustum(0f, 0f, r * 0.8f, r * 0.8f, r * 1.45f, r * 1.45f, hy - 0.12f, hy - 0.07f, r * 0.3f, r * 0.6f, mat, false, false);
        b.Frustum(0f, 0f, r * 1.45f, r * 1.45f, 0.003f, 0.003f, hy - 0.07f, hy, r * 0.6f, 0f, mat, false, false);
    }

    /// Gate leaf: frame, rails, bars with finials.
    static void Gate(MB b, float sx, float sy, float sz, string mat)
    {
        bool swap = sz > sx;
        b.Swap = swap;
        float hu = (swap ? sz : sx) / 2f, hw = (swap ? sx : sz) / 2f, hy = sy / 2f;
        float t = Mathf.Min(0.05f, hw);
        float top = hy - 0.2f;
        b.Box(-hu + 0.01f, -hy + 0.1f, -t, hu - 0.01f, -hy + 0.18f, t, mat);
        b.Box(-hu + 0.01f, top - 0.08f, -t, hu - 0.01f, top, t, mat);
        b.Box(-hu + 0.01f, -0.04f, -t * 0.8f, hu - 0.01f, 0.04f, t * 0.8f, mat);
        b.Box(-hu, -hy + 0.1f, -t * 1.15f, -hu + 0.08f, top + 0.01f, t * 1.15f, mat);
        b.Box(hu - 0.08f, -hy + 0.1f, -t * 1.15f, hu, top + 0.01f, t * 1.15f, mat);
        for (float u = -hu + 0.2f; u < hu - 0.12f; u += 0.14f)
        {
            float r = t * 0.5f;
            b.Box(u - r, -hy + 0.05f, -r, u + r, top + 0.04f, r, mat);
            b.Frustum(u, 0f, r * 1.4f, r * 1.4f, 0.003f, 0.003f, top + 0.04f, hy, 0f, 0f, mat, false, true);
        }
        b.Swap = false;
    }

    /// Cart wheel lying in the box (axle along the thin axis): rim, hub and spokes.
    static void Wheel(MB b, float sx, float sy, float sz, string mat)
    {
        Vector3 s = new Vector3(sx, sy, sz);
        int a = s.x <= s.y && s.x <= s.z ? 0 : (s.y <= s.z ? 1 : 2);
        b.Axis = a;
        float R = Mathf.Min(s[(a + 1) % 3], s[(a + 2) % 3]) * 0.5f, w = s[a] * 0.5f;
        const int seg = 20;
        for (int i = 0; i < seg; i++)
        {
            float a0 = i * Mathf.PI * 2f / seg, a1 = (i + 1) * Mathf.PI * 2f / seg;
            b.RingSegment(a0, a1, R - 0.1f, R, -w * 0.5f, w * 0.5f, "Bois");
            b.RingSegment(a0, a1, R - 0.012f, R + 0.012f, -w * 0.55f, w * 0.55f, mat);
        }
        b.Frustum(0f, 0f, 0.14f, 0.14f, 0.14f, 0.14f, -w, w, 0.05f, 0.05f, mat, true, true);
        for (int i = 0; i < 8; i++) b.Spoke(i * Mathf.PI / 4f, 0.12f, R - 0.08f, 0.035f, "Bois");
        b.Axis = 1;
    }

    // ================================================================ mesh builder

    /// Builds flat-shaded meshes with box-projected UVs in metres (divided by each texture's real size).
    class MB
    {
        readonly List<Vector3> v = new List<Vector3>();
                readonly List<Vector2> uv = new List<Vector2>();
        readonly List<string> order = new List<string>();
        readonly Dictionary<string, List<int>> tris = new Dictionary<string, List<int>>();
        readonly System.Random rng;
        readonly Vector2 uvOffset;
        static readonly Dictionary<Mesh, string[]> matNames = new Dictionary<Mesh, string[]>();

        /// Swap: u/w (x/z) exchanged. Axis: which world axis plays "up" for frustums and rings (0 x, 1 y, 2 z).
        public bool Swap;
        public int Axis = 1;

        public MB(int seed)
        {
            rng = new System.Random(seed);
            uvOffset = new Vector2((float)rng.NextDouble(), (float)rng.NextDouble());
        }

        public float Rand() => (float)rng.NextDouble();
        public int VertexCount => v.Count;

        public static string MatOf(Mesh m, int i) => matNames.TryGetValue(m, out var a) && i < a.Length ? a[i] : "Sombre";

        Vector3 Map(Vector3 p)
        {
            if (Swap) p = new Vector3(p.z, p.y, p.x);
            if (Axis == 0) return new Vector3(p.y, p.x, p.z);
            if (Axis == 2) return new Vector3(p.x, p.z, p.y);
            return p;
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, string mat)
        {
            a = Map(a); b = Map(b); c = Map(c); d = Map(d); outward = Map(outward);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, outward) < 0f) { var t = b; b = d; d = t; n = -n; }
            n.Normalize();
            Face(new[] { a, b, c, d }, n, mat, true);
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, string mat)
        {
            a = Map(a); b = Map(b); c = Map(c); outward = Map(outward);
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) return;
            if (Vector3.Dot(n, outward) < 0f) { var t = b; b = c; c = t; n = -n; }
            n.Normalize();
            Face(new[] { a, b, c }, n, mat, false);
        }

        void Face(Vector3[] p, Vector3 n, string mat, bool quad)
        {
            if (!tris.TryGetValue(mat, out var list)) { list = new List<int>(); tris[mat] = list; order.Add(mat); }
            float tile = TileOf.TryGetValue(mat, out var ts) ? ts : 1f;
            Vector3 an = new Vector3(Mathf.Abs(n.x), Mathf.Abs(n.y), Mathf.Abs(n.z));
            int i0 = v.Count;
            foreach (var q in p)
            {
                Vector2 t = an.x >= an.y && an.x >= an.z ? new Vector2(q.z, q.y) : an.y >= an.z ? new Vector2(q.x, q.z) : new Vector2(q.x, q.y);
                v.Add(q); uv.Add(t / tile + uvOffset);
            }
            list.Add(i0); list.Add(i0 + 1); list.Add(i0 + 2);
            if (quad) { list.Add(i0); list.Add(i0 + 2); list.Add(i0 + 3); }
        }

        public void Box(float x0, float y0, float z0, float x1, float y1, float z1, string mat) =>
            BoxV(new Vector3(x0, y0, z0), new Vector3(x1, y1, z1), mat);

        public void BoxV(Vector3 a, Vector3 b, string mat)
        {
            Vector3 c = (a + b) * 0.5f;
            var P = new Vector3[8];
            for (int i = 0; i < 8; i++) P[i] = new Vector3((i & 1) == 0 ? a.x : b.x, (i & 2) == 0 ? a.y : b.y, (i & 4) == 0 ? a.z : b.z);
            Quad(P[0], P[2], P[6], P[4], Vector3.left, mat);
            Quad(P[1], P[3], P[7], P[5], Vector3.right, mat);
            Quad(P[0], P[1], P[5], P[4], Vector3.down, mat);
            Quad(P[2], P[3], P[7], P[6], Vector3.up, mat);
            Quad(P[0], P[1], P[3], P[2], Vector3.back, mat);
            Quad(P[4], P[5], P[7], P[6], Vector3.forward, mat);
        }

        /// Bevel strip along u on both faces (w = ±hw), from depth d at y down to the wall face at y + h.
        public void Slope(float u0, float u1, float y, float h, float hw, float d, string mat)
        {
            foreach (float f in new[] { -1f, 1f })
                Quad(new Vector3(u0, y, f * (hw + d)), new Vector3(u1, y, f * (hw + d)), new Vector3(u1, y + h, f * hw), new Vector3(u0, y + h, f * hw), new Vector3(0f, 1f, f), mat);
        }

        /// Same, under a projecting band: from the wall face at y - h out to depth d at y.
        public void SlopeDown(float u0, float u1, float y, float h, float hw, float d, string mat)
        {
            foreach (float f in new[] { -1f, 1f })
                Quad(new Vector3(u0, y - h, f * hw), new Vector3(u1, y - h, f * hw), new Vector3(u1, y, f * (hw + d)), new Vector3(u0, y, f * (hw + d)), new Vector3(0f, -1f, f), mat);
        }

        /// Raised rectangular moulding on the face w = face (side f = ±1).
        public void Frame(float u0, float y0, float u1, float y1, float face, float f, float width, float depth, string mat)
        {
            float wa = f > 0 ? face : face - depth, wb = f > 0 ? face + depth : face;
            Box(u0, y0, wa, u1, y0 + width, wb, mat);
            Box(u0, y1 - width, wa, u1, y1, wb, mat);
            Box(u0, y0 + width, wa, u0 + width, y1 - width, wb, mat);
            Box(u1 - width, y0 + width, wa, u1, y1 - width, wb, mat);
        }

        static Vector3[] Ring(float cx, float cz, float hx, float hz, float ch, float y)
        {
            ch = Mathf.Clamp(ch, 0f, Mathf.Min(hx, hz) * 0.95f);
            if (ch < 1e-4f)
                return new[] { new Vector3(cx - hx, y, cz - hz), new Vector3(cx + hx, y, cz - hz), new Vector3(cx + hx, y, cz + hz), new Vector3(cx - hx, y, cz + hz) };
            return new[]
            {
                new Vector3(cx - hx + ch, y, cz - hz), new Vector3(cx + hx - ch, y, cz - hz), new Vector3(cx + hx, y, cz - hz + ch), new Vector3(cx + hx, y, cz + hz - ch),
                new Vector3(cx + hx - ch, y, cz + hz), new Vector3(cx - hx + ch, y, cz + hz), new Vector3(cx - hx, y, cz + hz - ch), new Vector3(cx - hx, y, cz - hz + ch),
            };
        }

        /// Prism or frustum along the current axis, rectangular section with chamfered corners at each end.
        public void Frustum(float cx, float cz, float hx0, float hz0, float hx1, float hz1, float y0, float y1, float ch0, float ch1, string mat, bool capTop, bool capBottom, bool swapOnce = false)
        {
            bool sw = Swap;
            if (swapOnce) Swap = !Swap;
            bool cham = ch0 > 1e-4f || ch1 > 1e-4f;
            var A = Ring(cx, cz, hx0, hz0, cham ? Mathf.Max(ch0, 1e-3f) : 0f, y0);
            var B = Ring(cx, cz, hx1, hz1, cham ? Mathf.Max(ch1, 1e-3f) : 0f, y1);
            int n = A.Length;
            var c = new Vector3(cx, (y0 + y1) * 0.5f, cz);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var mid = (A[i] + A[j] + B[i] + B[j]) * 0.25f;
                var o = mid - c; o.y = 0f;
                Quad(A[i], A[j], B[j], B[i], o, mat);
            }
            if (capTop) for (int i = 1; i < n - 1; i++) Tri(B[0], B[i], B[i + 1], Vector3.up, mat);
            if (capBottom) for (int i = 1; i < n - 1; i++) Tri(A[0], A[i], A[i + 1], Vector3.down, mat);
            Swap = sw;
        }

        /// Ring segment around the current axis (radius r0..r1, along the axis y0..y1).
        public void RingSegment(float a0, float a1, float r0, float r1, float y0, float y1, string mat)
        {
            Vector3 P(float a, float r, float y) => new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
            float am = (a0 + a1) * 0.5f;
            var outDir = new Vector3(Mathf.Cos(am), 0f, Mathf.Sin(am));
            Quad(P(a0, r1, y0), P(a1, r1, y0), P(a1, r1, y1), P(a0, r1, y1), outDir, mat);
            Quad(P(a0, r0, y0), P(a1, r0, y0), P(a1, r0, y1), P(a0, r0, y1), -outDir, mat);
            Quad(P(a0, r0, y1), P(a1, r0, y1), P(a1, r1, y1), P(a0, r1, y1), Vector3.up, mat);
            Quad(P(a0, r0, y0), P(a1, r0, y0), P(a1, r1, y0), P(a0, r1, y0), Vector3.down, mat);
        }

        /// Square spoke from radius r0 to r1 at angle a, in the plane of the wheel.
        public void Spoke(float a, float r0, float r1, float t, string mat)
        {
            Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), s = new Vector3(-d.z, 0f, d.x) * t, up = Vector3.up * t;
            Vector3 p0 = d * r0, p1 = d * r1;
            Quad(p0 - s - up, p1 - s - up, p1 + s - up, p0 + s - up, Vector3.down, mat);
            Quad(p0 - s + up, p1 - s + up, p1 + s + up, p0 + s + up, Vector3.up, mat);
            Quad(p0 - s - up, p1 - s - up, p1 - s + up, p0 - s + up, -s, mat);
            Quad(p0 + s - up, p1 + s - up, p1 + s + up, p0 + s + up, s, mat);
        }

        /// Random displacement of the vertices added since `start` (base vertices at y = floorY stay on the ground).
        public void Jitter(int start, Vector3 amp, float floorY)
        {
            var moved = new Dictionary<Vector3, Vector3>();
            for (int i = start; i < v.Count; i++)
            {
                var p = v[i];
                var k = new Vector3(Mathf.Round(p.x * 1000f), Mathf.Round(p.y * 1000f), Mathf.Round(p.z * 1000f));
                if (!moved.TryGetValue(k, out var off))
                {
                    off = new Vector3((Rand() - 0.5f) * 2f * amp.x, (Rand() - 0.5f) * 2f * amp.y, (Rand() - 0.5f) * 2f * amp.z);
                    if (Mathf.Abs(p.y - floorY) < 1e-3f) off.y = 0f;
                    // inward only, so the lump stays inside its collider
                    off.x = -Mathf.Abs(off.x) * Mathf.Sign(p.x);
                    off.z = -Mathf.Abs(off.z) * Mathf.Sign(p.z);
                    if (off.y > 0f && p.y > floorY + 1e-3f) off.y = -off.y;
                    moved[k] = off;
                }
                v[i] = p + off;
            }
        }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            if (v.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(v);
            m.SetUVs(0, uv);
            m.subMeshCount = order.Count;
            for (int i = 0; i < order.Count; i++) m.SetTriangles(tris[order[i]], i);
            // Jittered rocks need real normals, the rest is flat-shaded already.
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            matNames[m] = order.ToArray();
            return m;
        }
    }
}
