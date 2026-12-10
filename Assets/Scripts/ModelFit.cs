using UnityEngine;

/// <summary>
/// Fits an imported 3D model inside a parent transform: scales it so its extent along one axis
/// matches a length, puts the low end of that axis at a given coordinate and centers the other axes.
/// Used to put the Asset Store sword / shovel models where the old cube weapons were.
/// </summary>
public static class ModelFit
{
    /// <param name="axis">0 = X, 1 = Y, 2 = Z (in parent space).</param>
    public static GameObject Fit(GameObject source, Transform parent, Quaternion localRot, int axis, float length, float lowEnd, int layer = -1)
    {
        var go = Object.Instantiate(source, parent, false);
        go.name = source.name;
        go.transform.localRotation = localRot;
        go.transform.localPosition = Vector3.zero;
        go.transform.localScale = Vector3.one;

        Bounds b = LocalBounds(go, parent);
        float s = length / Mathf.Max(0.0001f, b.size[axis]);
        go.transform.localScale = Vector3.one * s;
        Vector3 c = b.center * s;
        Vector3 pos = -c;
        pos[axis] = lowEnd - b.min[axis] * s;
        go.transform.localPosition = pos;

        foreach (var col in go.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(col);
        if (layer >= 0) foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        return go;
    }

    static Bounds LocalBounds(GameObject go, Transform space)
    {
        bool init = false;
        var b = new Bounds();
        foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!mf.sharedMesh) continue;
            var mb = mf.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = mb.center + Vector3.Scale(mb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = space.InverseTransformPoint(mf.transform.TransformPoint(corner));
                if (!init) { b = new Bounds(p, Vector3.zero); init = true; } else b.Encapsulate(p);
            }
        }
        return b;
    }
}
