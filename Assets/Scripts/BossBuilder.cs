using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Builds the Colossus out of cubes (greybox). Called by the editor arena builder;
/// the result is saved in the scene so it can be tweaked by hand in Unity.
/// </summary>
public static class BossBuilder
{
    public struct Mats
    {
        public Material stone, iron, dark, core, eye, crack, edge;
        public GameObject weaponModel;   // optional imported model replacing the cube cleaver (visual only)
    }

    const int BossLayer = 9;
    static Boss bossRef;
    static Mesh cubeMesh;

    public static Boss Build(Vector3 position, float yaw, Mats m)
    {
        var root = new GameObject("Colosse");
        root.transform.position = position;
        root.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        root.layer = BossLayer;
        var boss = root.AddComponent<Boss>();
        boss.bossName = "LE COLOSSE";
        bossRef = boss;
        var solids = new List<Collider>();

        // ---------------------------------------------------------------- hips & legs
        var hips = Pivot("Hips", root.transform, new Vector3(0f, 5f, 0f));
        Cube("Pelvis", hips, new Vector3(0f, 0f, 0f), new Vector3(3.2f, 1.4f, 2.0f), m.iron, Col.Solid);
        Cube("Skirt_Front", hips, new Vector3(0f, -1.15f, 1.15f), new Vector3(3.0f, 1.5f, 0.25f), m.stone, Col.Solid);
        Cube("Skirt_Back", hips, new Vector3(0f, -1.15f, -1.15f), new Vector3(3.0f, 1.5f, 0.25f), m.stone, Col.Solid);
        Cube("Skirt_L", hips, new Vector3(-1.65f, -1.15f, 0f), new Vector3(0.25f, 1.5f, 2.5f), m.stone, Col.Solid);
        Cube("Skirt_R", hips, new Vector3(1.65f, -1.15f, 0f), new Vector3(0.25f, 1.5f, 2.5f), m.stone, Col.Solid);
        var socketBelly = Pivot("Socket_Belly", hips, new Vector3(0f, -1.35f, 0f));

        Transform thighR, shinR, thighL, shinL;
        BuildLeg("R", hips, 1.1f, m, out thighR, out shinR);
        BuildLeg("L", hips, -1.1f, m, out thighL, out shinL);

        var footR = BuildFoot("Foot_R", root.transform, new Vector3(1.25f, 0.5f, 0.2f), m);
        var footL = BuildFoot("Foot_L", root.transform, new Vector3(-1.25f, 0.5f, -0.2f), m);

        // ---------------------------------------------------------------- torso
        var torso = Pivot("Torso", hips, new Vector3(0f, 0.7f, 0f));
        Cube("Abdomen", torso, new Vector3(0f, 0.35f, 0f), new Vector3(3.0f, 1.1f, 1.9f), m.iron, Col.Solid);
        Cube("Chest", torso, new Vector3(0f, 1.9f, 0f), new Vector3(4.0f, 3.4f, 2.4f), m.stone, Col.Solid);
        Cube("ChestPlate", torso, new Vector3(0f, 2.3f, 1.25f), new Vector3(3.2f, 2.0f, 0.3f), m.iron, Col.Solid);
        Cube("Fin_L", torso, new Vector3(-0.85f, 2.4f, -1.6f), new Vector3(0.3f, 1.9f, 0.9f), m.iron, Col.Solid);
        Cube("Fin_R", torso, new Vector3(0.85f, 2.4f, -1.6f), new Vector3(0.3f, 1.9f, 0.9f), m.iron, Col.Solid);
        Cube("Fin_Top", torso, new Vector3(0f, 3.45f, -1.6f), new Vector3(2.0f, 0.25f, 0.9f), m.iron, Col.Solid);
        Cube("Spine_1", torso, new Vector3(0f, 1.2f, -1.35f), new Vector3(0.5f, 0.5f, 0.5f), m.iron, Col.Solid);
        Cube("Spine_2", torso, new Vector3(0f, 0.4f, -1.2f), new Vector3(0.5f, 0.5f, 0.5f), m.iron, Col.Solid);
        var socketBack = Pivot("Socket_Back", torso, new Vector3(0f, 2.4f, -1.4f));
        Cube("Pad_L", torso, new Vector3(-2.5f, 3.4f, 0f), new Vector3(1.9f, 1.2f, 2.1f), m.iron, Col.Solid);
        Cube("Pad_R", torso, new Vector3(2.5f, 3.4f, 0f), new Vector3(1.9f, 1.2f, 2.1f), m.iron, Col.Solid);

        // Glowing cracks that appear with each phase.
        var p2 = new List<GameObject>
        {
            Cube("Crack2_a", torso, new Vector3(-0.9f, 1.6f, 1.21f), new Vector3(0.1f, 1.6f, 0.04f), m.crack, Col.None, Quaternion.Euler(0f, 0f, 18f)),
            Cube("Crack2_b", torso, new Vector3(1.1f, 1.2f, 1.21f), new Vector3(0.1f, 1.2f, 0.04f), m.crack, Col.None, Quaternion.Euler(0f, 0f, -25f)),
            Cube("Crack2_c", torso, new Vector3(1.6f, 2.6f, -1.21f), new Vector3(0.1f, 1.4f, 0.04f), m.crack, Col.None, Quaternion.Euler(0f, 0f, 30f)),
        };
        var p3 = new List<GameObject>
        {
            Cube("Crack3_a", torso, new Vector3(0.3f, 2.9f, 1.42f), new Vector3(0.12f, 1.8f, 0.04f), m.crack, Col.None, Quaternion.Euler(0f, 0f, -10f)),
            Cube("Crack3_b", torso, new Vector3(-1.5f, 2.7f, -1.21f), new Vector3(0.12f, 1.8f, 0.04f), m.crack, Col.None, Quaternion.Euler(0f, 0f, -35f)),
            Cube("Crack3_c", torso, new Vector3(2.01f, 1.6f, 0.3f), new Vector3(0.04f, 1.8f, 0.12f), m.crack, Col.None, Quaternion.Euler(20f, 0f, 0f)),
            Cube("Crack3_d", torso, new Vector3(-2.01f, 1.4f, -0.2f), new Vector3(0.04f, 1.6f, 0.12f), m.crack, Col.None, Quaternion.Euler(-25f, 0f, 0f)),
        };

        // ---------------------------------------------------------------- head
        var head = Pivot("Head", torso, new Vector3(0f, 3.7f, 0.1f));
        Cube("Skull", head, new Vector3(0f, 0.9f, 0.1f), new Vector3(1.8f, 1.8f, 1.9f), m.stone, Col.Solid);
        Cube("Jaw", head, new Vector3(0f, 0.2f, 0.55f), new Vector3(1.5f, 0.5f, 1.0f), m.iron, Col.Solid);
        Cube("Brow", head, new Vector3(0f, 1.3f, 1.05f), new Vector3(1.95f, 0.28f, 0.3f), m.iron, Col.Solid);
        Cube("Eye_L", head, new Vector3(-0.42f, 1.0f, 1.07f), new Vector3(0.4f, 0.13f, 0.06f), m.eye, Col.None);
        Cube("Eye_R", head, new Vector3(0.42f, 1.0f, 1.07f), new Vector3(0.4f, 0.13f, 0.06f), m.eye, Col.None);
        Cube("Crown_F", head, new Vector3(0f, 1.95f, 0.85f), new Vector3(1.9f, 0.6f, 0.2f), m.iron, Col.Solid);
        Cube("Crown_B", head, new Vector3(0f, 1.95f, -0.85f), new Vector3(1.9f, 0.6f, 0.2f), m.iron, Col.Solid);
        Cube("Crown_L", head, new Vector3(-0.85f, 1.95f, 0f), new Vector3(0.2f, 0.6f, 1.9f), m.iron, Col.Solid);
        Cube("Crown_R", head, new Vector3(0.85f, 1.95f, 0f), new Vector3(0.2f, 0.6f, 1.9f), m.iron, Col.Solid);
        for (int i = 0; i < 4; i++)
        {
            float sx = (i & 1) == 0 ? -0.85f : 0.85f, sz = (i & 2) == 0 ? -0.85f : 0.85f;
            Cube("Spike_" + i, head, new Vector3(sx, 2.5f, sz), new Vector3(0.22f, 0.6f, 0.22f), m.iron, Col.None);
        }
        var socketHead = Pivot("Socket_Head", head, new Vector3(0f, 2.0f, 0f));
        var eyeLightGo = new GameObject("EyeLight");
        eyeLightGo.transform.SetParent(head, false);
        eyeLightGo.transform.localPosition = new Vector3(0f, 1.0f, 1.6f);
        var eyeLight = eyeLightGo.AddComponent<Light>();
        eyeLight.type = LightType.Point;
        eyeLight.color = new Color(1f, 0.45f, 0.15f);
        eyeLight.range = 4f;
        eyeLight.intensity = 1.3f;

        // ---------------------------------------------------------------- arms
        BuildArm("R", torso, 2.5f, m, out var upperR, out var lowerR, out var handR);
        BuildArm("L", torso, -2.5f, m, out var upperL, out var lowerL, out var handL);
        Cube("Fist_L", handL, new Vector3(0f, 0f, 0.5f), new Vector3(1.45f, 1.45f, 1.45f), m.stone, Col.Trigger);
        Cube("Fist_R", handR, new Vector3(0f, 0f, 0.3f), new Vector3(1.1f, 1.1f, 1.1f), m.stone, Col.Trigger);

        // Weapon: a huge cleaver. Built along +Z; width along Y so the edge faces the sweep.
        var weapon = Pivot("Weapon", handR, Vector3.zero);
        Cube("Grip", weapon, new Vector3(0f, 0f, 0.4f), new Vector3(0.35f, 0.35f, 1.8f), m.dark, Col.Trigger);
        Cube("Guard", weapon, new Vector3(0f, 0f, 1.35f), new Vector3(0.5f, 1.8f, 0.45f), m.iron, Col.Trigger);
        Cube("Blade", weapon, new Vector3(0f, 0.05f, 4.6f), new Vector3(0.28f, 1.25f, 6.2f), m.iron, Col.Trigger);
        Cube("Edge", weapon, new Vector3(0f, -0.62f, 4.6f), new Vector3(0.3f, 0.1f, 6.2f), m.edge, Col.None);
        Cube("BladeTip", weapon, new Vector3(0f, -0.05f, 7.75f), new Vector3(0.28f, 1.0f, 0.5f), m.iron, Col.Trigger, Quaternion.Euler(30f, 0f, 0f));
        var tip = Pivot("WeaponTip", weapon, new Vector3(0f, 0f, 7.9f));
        if (m.weaponModel)
        {
            // Imported model (giant shovel): long axis along +Z from the fist, blade width along Y like the cleaver.
            // The cube cleaver stays as invisible triggers so sword hits on the weapon still register.
            foreach (var r in weapon.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            var model = ModelFit.Fit(m.weaponModel, weapon, Quaternion.LookRotation(Vector3.right, Vector3.forward), 2, 8.6f, -0.7f, BossLayer);
            model.name = "Pelle";
        }

        // ---------------------------------------------------------------- core (weak point)
        var coreGo = new GameObject("Core");
        coreGo.layer = BossLayer;
        coreGo.transform.SetParent(socketBack, false);
        var wp = coreGo.AddComponent<WeakPoint>();
        var sc = coreGo.AddComponent<SphereCollider>();
        sc.radius = 0.6f;
        wp.col = sc;
        var vis = Pivot("CoreVisual", coreGo.transform, Vector3.zero);
        Cube("Gem", vis, Vector3.zero, Vector3.one * 0.8f, m.core, Col.None, Quaternion.Euler(45f, 0f, 45f));
        Cube("Gem2", vis, Vector3.zero, Vector3.one * 0.6f, m.core, Col.None, Quaternion.Euler(0f, 45f, 0f));
        wp.visual = vis;
        var lg = new GameObject("CoreLight");
        lg.transform.SetParent(coreGo.transform, false);
        var l = lg.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = new Color(1f, 0.55f, 0.18f);
        l.range = 6.5f;
        l.intensity = 2.2f;
        wp.glow = l;
        var hum = coreGo.AddComponent<AudioSource>();
        hum.playOnAwake = false;
        hum.loop = true;
        hum.spatialBlend = 1f;
        hum.rolloffMode = AudioRolloffMode.Logarithmic;
        hum.minDistance = 3f;
        hum.maxDistance = 45f;
        hum.volume = 0.6f;
        hum.dopplerLevel = 0f;
        wp.hum = hum;

        // ---------------------------------------------------------------- wire up
        boss.hips = hips; boss.torso = torso; boss.head = head;
        boss.upperR = upperR; boss.lowerR = lowerR; boss.handR = handR; boss.weaponR = weapon; boss.weaponTip = tip;
        boss.upperL = upperL; boss.lowerL = lowerL; boss.handL = handL;
        boss.thighR = thighR; boss.shinR = shinR; boss.footR = footR;
        boss.thighL = thighL; boss.shinL = shinL; boss.footL = footL;
        boss.core = wp;
        boss.socketBack = socketBack; boss.socketBelly = socketBelly; boss.socketHead = socketHead;
        boss.phase2Objects = p2.ToArray();
        boss.phase3Objects = p3.ToArray();
        boss.eyeLights = new[] { eyeLight };
        return boss;
    }

    static void BuildLeg(string side, Transform hips, float x, Mats m, out Transform thigh, out Transform shin)
    {
        thigh = Pivot("Thigh_" + side, hips, new Vector3(x, -0.4f, 0f));
        thigh.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        Cube("ThighMesh_" + side, thigh, new Vector3(0f, 0f, 1.2f), new Vector3(1.05f, 1.05f, 2.4f), m.stone, Col.Solid);
        shin = Pivot("Shin_" + side, thigh, new Vector3(0f, 0f, 2.4f));
        Cube("Knee_" + side, shin, Vector3.zero, new Vector3(1.25f, 1.25f, 1.1f), m.iron, Col.Solid);
        Cube("ShinMesh_" + side, shin, new Vector3(0f, 0f, 1.05f), new Vector3(0.95f, 0.95f, 2.1f), m.iron, Col.Solid);
    }

    static Transform BuildFoot(string name, Transform root, Vector3 pos, Mats m)
    {
        var f = Pivot(name, root, pos);
        Cube(name + "_Mesh", f, new Vector3(0f, -0.25f, 0.35f), new Vector3(1.35f, 0.5f, 2.1f), m.iron, Col.Solid);
        Cube(name + "_Toe", f, new Vector3(0f, -0.32f, 1.55f), new Vector3(1.2f, 0.36f, 0.5f), m.stone, Col.Solid);
        return f;
    }

    static void BuildArm(string side, Transform torso, float x, Mats m, out Transform upper, out Transform lower, out Transform hand)
    {
        upper = Pivot("UpperArm_" + side, torso, new Vector3(x, 3.0f, 0f));
        upper.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        Cube("UpperArmMesh_" + side, upper, new Vector3(0f, 0f, 1.7f), new Vector3(1.0f, 1.0f, 3.4f), m.stone, Col.Trigger);
        lower = Pivot("Forearm_" + side, upper, new Vector3(0f, 0f, 3.4f));
        Cube("Elbow_" + side, lower, Vector3.zero, new Vector3(1.1f, 1.1f, 1.1f), m.iron, Col.Trigger);
        Cube("ForearmMesh_" + side, lower, new Vector3(0f, 0f, 1.6f), new Vector3(0.95f, 0.95f, 3.2f), m.iron, Col.Trigger);
        hand = Pivot("Hand_" + side, lower, new Vector3(0f, 0f, 3.2f));
    }

    enum Col { None, Solid, Trigger }

    static Transform Pivot(string name, Transform parent, Vector3 localPos)
    {
        var go = new GameObject(name);
        go.layer = BossLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        return go.transform;
    }

    static GameObject Cube(string name, Transform parent, Vector3 localPos, Vector3 size, Material mat, Col col, Quaternion? rot = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.layer = BossLayer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        var bc = go.GetComponent<BoxCollider>();
        if (col == Col.None) Object.DestroyImmediate(bc);
        else
        {
            bc.isTrigger = col == Col.Trigger;
            var part = go.AddComponent<BossPart>();
            part.boss = bossRef;
        }
        return go;
    }
}
