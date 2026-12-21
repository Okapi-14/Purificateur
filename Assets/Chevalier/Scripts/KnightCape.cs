using UnityEngine;

/// <summary>
/// Cape en lambeaux simulée (Verlet) : accrochée aux épaules du chevalier, elle suit ses mouvements,
/// flotte dans ses sauts et glisse sur son corps (sphères de collision). Bords déchirés par le shader Tissu.
/// </summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class KnightCape : MonoBehaviour
{
    [System.Serializable]
    public struct Sphere { public Transform bone; public Vector3 offset; public float radius; }

    public Transform anchor;                     // torse
    [Header("Accroche : un arc d'une épaule à l'autre, par-dessus le dos (repère du torse)")]
    public float halfWidth = 0.42f;              // demi-largeur aux épaules
    public float depth = 0.23f;                  // recul du milieu de l'arc (dos)
    public float anchorY = 0.46f;                // hauteur des épaules au-dessus du pivot du torse
    public float wrap = 72f;                     // ouverture de l'arc (°) : les bords reviennent sur le haut des épaulières
    public int cols = 16, rows = 18;
    public float length = 1.75f;                 // unités du modèle (mis à l'échelle du géant)
    public float widthFlare = 1.25f;             // la cape s'évase vers le bas
    public float gravity = 9.81f, damping = 0.985f, wind = 0.6f;
    public int iterations = 5;
    public Sphere[] spheres;

    Vector3[] pos, prev, verts;
    float restX, restY;
    Mesh mesh;
    Vector3 lastAnchor;
    bool init;

    void Start() { Build(); }

    void Build()
    {
        int n = cols * rows;
        pos = new Vector3[n]; prev = new Vector3[n]; verts = new Vector3[n];
        float sc = anchor.lossyScale.y;
        restX = Vector3.Distance(AnchorLocal(0), AnchorLocal(1)) * sc;
        restY = length * sc / (rows - 1);
        var uv = new Vector2[n];
        var tri = new int[(cols - 1) * (rows - 1) * 6];
        int k = 0;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                uv[r * cols + c] = new Vector2(c / (float)(cols - 1), r / (float)(rows - 1));
                if (r < rows - 1 && c < cols - 1)
                {
                    int a = r * cols + c;
                    tri[k++] = a; tri[k++] = a + 1; tri[k++] = a + cols;
                    tri[k++] = a + 1; tri[k++] = a + cols + 1; tri[k++] = a + cols;
                }
            }
        ResetPose();
        mesh = new Mesh { name = "Cape" };
        mesh.MarkDynamic();
        mesh.vertices = verts;
        mesh.uv = uv;
        mesh.triangles = tri;
        GetComponent<MeshFilter>().sharedMesh = mesh;
        init = true;
    }

    Vector3 AnchorLocal(int c)
    {
        float u = c / (float)(cols - 1);
        float a = (u - 0.5f) * 2f * wrap * Mathf.Deg2Rad;
        float e = Mathf.Abs(2f * u - 1f);
        return new Vector3(Mathf.Sin(a) * halfWidth, anchorY + 0.04f * e * e, -Mathf.Cos(a) * depth);
    }

    Vector3 AnchorPoint(int c) => anchor.TransformPoint(AnchorLocal(c));

    void ResetPose()
    {
        for (int c = 0; c < cols; c++)
        {
            Vector3 top = AnchorPoint(c);
            Vector3 outward = (top - anchor.position); outward.y = 0f;
            for (int r = 0; r < rows; r++)
            {
                float v = r / (float)(rows - 1);
                Vector3 p = top + Vector3.down * restY * r + outward.normalized * v * 0.15f * anchor.lossyScale.y;
                pos[r * cols + c] = prev[r * cols + c] = p;
            }
        }
        lastAnchor = anchor.position;
        UpdateMesh();
    }

    void LateUpdate()
    {
        if (!init || !anchor) return;
        float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
        if (dt <= 0f) return;
        float sc = anchor.lossyScale.y;
        if ((anchor.position - lastAnchor).sqrMagnitude > 4f * sc * sc) ResetPose();
        lastAnchor = anchor.position;

        float tt = Time.time;
        Vector3 w = new Vector3(Mathf.Sin(tt * 0.7f) * 0.6f + Mathf.Sin(tt * 2.3f) * 0.3f, 0f, Mathf.Sin(tt * 0.5f + 1f) * 0.5f) * wind * Mathf.Sqrt(sc);
        Vector3 acc = Vector3.down * gravity + w;
        for (int r = 1; r < rows; r++)
            for (int c = 0; c < cols; c++)
            {
                int i = r * cols + c;
                Vector3 p = pos[i];
                Vector3 v = (p - prev[i]) * damping;
                prev[i] = p;
                pos[i] = p + v + acc * dt * dt;
            }
        for (int c = 0; c < cols; c++) { pos[c] = AnchorPoint(c); prev[c] = pos[c]; }

        for (int it = 0; it < iterations; it++)
        {
            for (int r = 0; r < rows; r++)
                for (int c = 0; c < cols; c++)
                {
                    int i = r * cols + c;
                    float flare = Mathf.Lerp(1f, widthFlare, r / (float)(rows - 1));
                    if (c < cols - 1) Satisfy(i, i + 1, restX * flare, r == 0);
                    if (r < rows - 1) Satisfy(i, i + cols, restY, r == 0);
                    if (r < rows - 2) Satisfy(i, i + cols * 2, restY * 2f * 0.98f, r == 0, 0.3f);
                }
            Collide();
            for (int c = 0; c < cols; c++) pos[c] = AnchorPoint(c);
        }
        UpdateMesh();
    }

    void Satisfy(int a, int b, float rest, bool aPinned, float stiff = 1f)
    {
        Vector3 d = pos[b] - pos[a];
        float len = d.magnitude;
        if (len < 1e-6f) return;
        float diff = (len - rest) / len * stiff;
        if (aPinned) pos[b] -= d * diff;
        else { pos[a] += d * diff * 0.5f; pos[b] -= d * diff * 0.5f; }
    }

    void Collide()
    {
        if (spheres == null) return;
        foreach (var s in spheres)
        {
            if (!s.bone) continue;
            Vector3 c = s.bone.TransformPoint(s.offset);
            float r = s.radius * s.bone.lossyScale.y;
            for (int i = cols; i < pos.Length; i++)
            {
                Vector3 d = pos[i] - c;
                float m = d.sqrMagnitude;
                if (m < r * r && m > 1e-8f) pos[i] = c + d * (r / Mathf.Sqrt(m));
            }
        }
        // jamais sous le sol
        for (int i = cols; i < pos.Length; i++) if (pos[i].y < 0.02f) pos[i].y = 0.02f;
    }

    void UpdateMesh()
    {
        if (mesh == null) return;
        for (int i = 0; i < pos.Length; i++) verts[i] = transform.InverseTransformPoint(pos[i]);
        mesh.vertices = verts;
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
    }
}
