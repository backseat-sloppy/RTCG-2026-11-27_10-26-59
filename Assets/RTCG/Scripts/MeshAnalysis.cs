using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace RTCG
{
    /// <summary>
    /// 12 NOV — Analysis of 3D objects, done on the scanned monkey mesh:
    ///   A. Octree: recursively split the vertices into 8 children until a leaf holds
    ///      few enough points; colour every vertex by its leaf and draw the leaf boxes.
    ///   B. PCA: covariance of the vertex positions → eigenvectors (main axes) and
    ///      eigenvalues (spread), drawn as axes plus the PCA-aligned bounding box.
    ///   C. Voxelisation: sample the surface, snap samples to a grid, colour each voxel
    ///      from the scan texture, then explode and re-assemble the voxels.
    /// </summary>
    public class MeshAnalysis : MonoBehaviour
    {
        [Header("Input")]
        public Mesh sourceMesh;               // must be Read/Write enabled
        public Texture2D colorTexture;        // readable copy of the scan's diffuse map
        public Material vertexColorMaterial;  // RTCG/VertexColor, lit
        public Material lineMaterial;         // RTCG/VertexColor, flat + bright
        public Material xrayLineMaterial;     // RTCG/VertexColor, ZTest Always
        public Material texturedMaterial;     // the scan's normal HDRP material

        [Header("Placement")]
        public Transform octreeRoot;
        public Transform pcaRoot;
        public Transform voxelRoot;

        [Header("Settings")]
        public int maxPointsPerLeaf = 64;
        public int maxDepth = 8;
        public float voxelSize = 0.0045f;
        public float explodeDistance = 0.12f;
        public float cycleSeconds = 7f;

        Vector3 m_Offset;            // puts the scan's base at the local origin
        Vector3[] m_Verts;
        int m_TriCount;
        Camera m_Cam;

        // A — octree
        class Node { public Bounds bounds; public List<int> idx; public int depth; }
        readonly List<Node> m_Leaves = new List<Node>();
        int m_MaxDepthReached;
        GameObject m_OctreeMeshGO, m_OctreeLinesGO;
        Mesh m_OctreeMesh, m_OctreeLines;
        bool m_ShowBoxes = true;

        // B — PCA
        Vector3 m_Mean;
        readonly Vector3[] m_Axes = new Vector3[3];
        readonly float[] m_Eig = new float[3];
        Vector3 m_ObbExtent;

        // C — voxels
        Mesh m_VoxelMesh;
        GameObject m_VoxelGO, m_VoxelSourceGO;
        Vector3[] m_VoxCenters, m_VoxDirs, m_VoxAxes, m_BaseVerts, m_AnimVerts;
        float[] m_VoxDelay;
        float m_T;
        bool m_Animate = true, m_ShowVoxels = true;

        void Start()
        {
            m_Cam = Camera.main;
            m_Verts = sourceMesh.vertices;
            m_TriCount = (int)(sourceMesh.GetIndexCount(0) / 3);
            Bounds b = sourceMesh.bounds;
            m_Offset = new Vector3(-b.center.x, -b.min.y, -b.center.z);

            BuildOctree();
            BuildPCA();
            BuildVoxels();
        }

        // ------------------------------------------------------------------ helpers
        GameObject MakeChild(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = m_Offset;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static void AddBoxEdges(List<Vector3> v, List<Color> c, Vector3[] corners, Color col)
        {
            int[] e = { 0,1, 1,3, 3,2, 2,0, 4,5, 5,7, 7,6, 6,4, 0,4, 1,5, 2,6, 3,7 };
            for (int i = 0; i < e.Length; i++) { v.Add(corners[e[i]]); c.Add(col); }
        }

        static Vector3[] BoxCorners(Vector3 center, Vector3 ext, Vector3 ax, Vector3 ay, Vector3 az)
        {
            var c = new Vector3[8];
            for (int i = 0; i < 8; i++)
            {
                float sx = (i & 1) != 0 ? 1 : -1, sy = (i & 2) != 0 ? 1 : -1, sz = (i & 4) != 0 ? 1 : -1;
                c[i] = center + ax * (sx * ext.x) + ay * (sy * ext.y) + az * (sz * ext.z);
            }
            return c;
        }

        static Mesh LineMesh(string name, List<Vector3> v, List<Color> c)
        {
            var m = new Mesh { name = name, indexFormat = IndexFormat.UInt32 };
            m.SetVertices(v);
            m.SetColors(c);
            var idx = new int[v.Count];
            for (int i = 0; i < idx.Length; i++) idx[i] = i;
            m.SetIndices(idx, MeshTopology.Lines, 0);
            m.RecalculateBounds();
            return m;
        }

        static Color LeafColor(int i)
        {
            float h = Mathf.Repeat(i * 0.61803398875f, 1f);
            return Color.HSVToRGB(h, 0.65f, 0.95f);
        }

        // ------------------------------------------------------------------ A. octree
        void BuildOctree()
        {
            m_Leaves.Clear();
            m_MaxDepthReached = 0;
            Bounds mb = sourceMesh.bounds;
            float size = Mathf.Max(mb.size.x, Mathf.Max(mb.size.y, mb.size.z)) * 1.001f;
            var root = new Node { bounds = new Bounds(mb.center, Vector3.one * size), idx = new List<int>(m_Verts.Length), depth = 0 };
            for (int i = 0; i < m_Verts.Length; i++) root.idx.Add(i);
            Split(root);

            var colors = new Color[m_Verts.Length];
            var lv = new List<Vector3>();
            var lc = new List<Color>();
            for (int li = 0; li < m_Leaves.Count; li++)
            {
                Color col = LeafColor(li);
                foreach (int vi in m_Leaves[li].idx) colors[vi] = col;
                var lb = m_Leaves[li].bounds;
                AddBoxEdges(lv, lc, BoxCorners(lb.center, lb.extents, Vector3.right, Vector3.up, Vector3.forward), col * 1.2f);
            }

            if (m_OctreeMesh == null)
            {
                m_OctreeMesh = Instantiate(sourceMesh);
                m_OctreeMesh.name = "Monkey (octree colours)";
                m_OctreeMeshGO = MakeChild(octreeRoot, "Octree coloured mesh", m_OctreeMesh, vertexColorMaterial);
            }
            m_OctreeMesh.colors = colors;

            if (m_OctreeLinesGO != null) Destroy(m_OctreeLinesGO);
            if (m_OctreeLines != null) Destroy(m_OctreeLines);
            m_OctreeLines = LineMesh("Octree leaves", lv, lc);
            m_OctreeLinesGO = MakeChild(octreeRoot, "Octree boxes", m_OctreeLines, lineMaterial);
            m_OctreeLinesGO.SetActive(m_ShowBoxes);
        }

        void Split(Node n)
        {
            m_MaxDepthReached = Mathf.Max(m_MaxDepthReached, n.depth);
            if (n.idx.Count <= maxPointsPerLeaf || n.depth >= maxDepth)
            {
                if (n.idx.Count > 0) m_Leaves.Add(n);
                return;
            }
            var kids = new Node[8];
            Vector3 c = n.bounds.center;
            Vector3 q = n.bounds.extents * 0.5f;
            for (int k = 0; k < 8; k++)
            {
                var off = new Vector3((k & 1) != 0 ? q.x : -q.x, (k & 2) != 0 ? q.y : -q.y, (k & 4) != 0 ? q.z : -q.z);
                kids[k] = new Node { bounds = new Bounds(c + off, n.bounds.size * 0.5f), idx = new List<int>(), depth = n.depth + 1 };
            }
            foreach (int i in n.idx)
            {
                Vector3 p = m_Verts[i];
                int k = (p.x >= c.x ? 1 : 0) | (p.y >= c.y ? 2 : 0) | (p.z >= c.z ? 4 : 0);
                kids[k].idx.Add(i);
            }
            foreach (var kid in kids) Split(kid);
        }

        // ------------------------------------------------------------------ B. PCA
        void BuildPCA()
        {
            int n = m_Verts.Length;
            Vector3 mean = Vector3.zero;
            foreach (var v in m_Verts) mean += v;
            mean /= n;
            double xx = 0, xy = 0, xz = 0, yy = 0, yz = 0, zz = 0;
            foreach (var v in m_Verts)
            {
                Vector3 d = v - mean;
                xx += d.x * d.x; xy += d.x * d.y; xz += d.x * d.z;
                yy += d.y * d.y; yz += d.y * d.z; zz += d.z * d.z;
            }
            var a = new double[3, 3] { { xx / n, xy / n, xz / n }, { xy / n, yy / n, yz / n }, { xz / n, yz / n, zz / n } };
            JacobiEigen(a, out double[] vals, out double[,] vecs);

            // sort descending
            int[] order = { 0, 1, 2 };
            System.Array.Sort(order, (i, j) => vals[j].CompareTo(vals[i]));
            for (int i = 0; i < 3; i++)
            {
                int o = order[i];
                m_Eig[i] = (float)vals[o];
                m_Axes[i] = new Vector3((float)vecs[0, o], (float)vecs[1, o], (float)vecs[2, o]).normalized;
            }
            // right-handed frame
            m_Axes[2] = Vector3.Cross(m_Axes[0], m_Axes[1]).normalized;
            m_Mean = mean;

            // PCA-aligned bounding box
            Vector3 min = Vector3.one * float.MaxValue, max = Vector3.one * float.MinValue;
            foreach (var v in m_Verts)
            {
                Vector3 d = v - mean;
                var p = new Vector3(Vector3.Dot(d, m_Axes[0]), Vector3.Dot(d, m_Axes[1]), Vector3.Dot(d, m_Axes[2]));
                min = Vector3.Min(min, p); max = Vector3.Max(max, p);
            }
            Vector3 centerLocal = (min + max) * 0.5f;
            m_ObbExtent = (max - min) * 0.5f;
            Vector3 obbCenter = mean + m_Axes[0] * centerLocal.x + m_Axes[1] * centerLocal.y + m_Axes[2] * centerLocal.z;

            MakeChild(pcaRoot, "Scan (textured)", sourceMesh, texturedMaterial);

            var lv = new List<Vector3>();
            var lc = new List<Color>();
            Color[] axisCols = { new Color(1f, 0.25f, 0.2f), new Color(0.3f, 1f, 0.3f), new Color(0.3f, 0.5f, 1f) };
            for (int i = 0; i < 3; i++)
            {
                float len = 2.5f * Mathf.Sqrt(Mathf.Max(1e-12f, m_Eig[i]));
                lv.Add(mean - m_Axes[i] * len); lc.Add(axisCols[i]);
                lv.Add(mean + m_Axes[i] * len); lc.Add(axisCols[i]);
            }
            MakeChild(pcaRoot, "PCA axes", LineMesh("PCA axes", lv, lc), xrayLineMaterial);

            var bv = new List<Vector3>();
            var bc = new List<Color>();
            AddBoxEdges(bv, bc, BoxCorners(obbCenter, m_ObbExtent, m_Axes[0], m_Axes[1], m_Axes[2]), new Color(1f, 0.85f, 0.3f));
            MakeChild(pcaRoot, "PCA bounding box", LineMesh("PCA OBB", bv, bc), lineMaterial);
        }

        static void JacobiEigen(double[,] a, out double[] d, out double[,] v)
        {
            v = new double[3, 3] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            d = new double[3];
            for (int sweep = 0; sweep < 50; sweep++)
            {
                double off = a[0, 1] * a[0, 1] + a[0, 2] * a[0, 2] + a[1, 2] * a[1, 2];
                if (off < 1e-30) break;
                for (int p = 0; p < 2; p++)
                    for (int q = p + 1; q < 3; q++)
                    {
                        if (System.Math.Abs(a[p, q]) < 1e-30) continue;
                        double theta = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                        double t = System.Math.Sign(theta) / (System.Math.Abs(theta) + System.Math.Sqrt(theta * theta + 1));
                        if (theta == 0) t = 1;
                        double c = 1 / System.Math.Sqrt(t * t + 1), s = t * c;
                        for (int k = 0; k < 3; k++)
                        {
                            double akp = a[k, p], akq = a[k, q];
                            a[k, p] = c * akp - s * akq;
                            a[k, q] = s * akp + c * akq;
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            double apk = a[p, k], aqk = a[q, k];
                            a[p, k] = c * apk - s * aqk;
                            a[q, k] = s * apk + c * aqk;
                        }
                        for (int k = 0; k < 3; k++)
                        {
                            double vkp = v[k, p], vkq = v[k, q];
                            v[k, p] = c * vkp - s * vkq;
                            v[k, q] = s * vkp + c * vkq;
                        }
                    }
            }
            for (int i = 0; i < 3; i++) d[i] = a[i, i];
        }

        // ------------------------------------------------------------------ C. voxels
        void BuildVoxels()
        {
            int[] tris = sourceMesh.triangles;
            Vector2[] uvs = sourceMesh.uv;
            var rng = new System.Random(7);
            var map = new Dictionary<Vector3Int, int>();
            var sumCol = new List<Color>();
            var cnt = new List<int>();
            var keys = new List<Vector3Int>();
            float inv = 1f / voxelSize;

            for (int t = 0; t < tris.Length; t += 3)
            {
                Vector3 a = m_Verts[tris[t]], b = m_Verts[tris[t + 1]], c = m_Verts[tris[t + 2]];
                Vector2 ua = uvs.Length > 0 ? uvs[tris[t]] : Vector2.zero;
                Vector2 ub = uvs.Length > 0 ? uvs[tris[t + 1]] : Vector2.zero;
                Vector2 uc = uvs.Length > 0 ? uvs[tris[t + 2]] : Vector2.zero;
                float area = Vector3.Cross(b - a, c - a).magnitude * 0.5f;
                int samples = Mathf.Clamp(Mathf.CeilToInt(area * inv * inv * 4f), 1, 400);
                for (int s = 0; s < samples; s++)
                {
                    float r1 = (float)rng.NextDouble(), r2 = (float)rng.NextDouble();
                    if (r1 + r2 > 1f) { r1 = 1f - r1; r2 = 1f - r2; }
                    Vector3 p = a + (b - a) * r1 + (c - a) * r2;
                    Vector2 uv = ua + (ub - ua) * r1 + (uc - ua) * r2;
                    var key = new Vector3Int(Mathf.FloorToInt(p.x * inv), Mathf.FloorToInt(p.y * inv), Mathf.FloorToInt(p.z * inv));
                    Color col = colorTexture != null ? colorTexture.GetPixelBilinear(uv.x, uv.y) : new Color(0.6f, 0.4f, 0.25f);
                    if (!map.TryGetValue(key, out int vi))
                    {
                        vi = keys.Count; map[key] = vi; keys.Add(key); sumCol.Add(Color.clear); cnt.Add(0);
                    }
                    sumCol[vi] += col; cnt[vi]++;
                }
            }

            int nv = keys.Count;
            m_VoxCenters = new Vector3[nv];
            m_VoxDirs = new Vector3[nv];
            m_VoxAxes = new Vector3[nv];
            m_VoxDelay = new float[nv];
            Bounds mb = sourceMesh.bounds;
            var verts = new List<Vector3>(nv * 24);
            var norms = new List<Vector3>(nv * 24);
            var cols = new List<Color>(nv * 24);
            var idx = new List<int>(nv * 36);
            float h = voxelSize * 0.46f;
            Vector3[] faceN = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

            for (int i = 0; i < nv; i++)
            {
                Vector3 c = ((Vector3)keys[i] + Vector3.one * 0.5f) * voxelSize;
                m_VoxCenters[i] = c;
                Vector3 dir = (c - mb.center);
                dir.y *= 0.5f;
                dir = (dir.normalized + new Vector3((float)rng.NextDouble() - 0.5f, (float)rng.NextDouble(), (float)rng.NextDouble() - 0.5f) * 0.8f).normalized;
                m_VoxDirs[i] = dir * (0.6f + 0.8f * (float)rng.NextDouble());
                m_VoxAxes[i] = Random.onUnitSphere;
                m_VoxDelay[i] = Mathf.InverseLerp(mb.min.y, mb.max.y, c.y);
                Color col = sumCol[i] / Mathf.Max(1, cnt[i]);
                col.a = 1f;

                foreach (var n in faceN)
                {
                    Vector3 u = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up;
                    Vector3 w = Vector3.Cross(n, u);
                    int start = verts.Count;
                    verts.Add(c + (n + u + w) * h);
                    verts.Add(c + (n - u + w) * h);
                    verts.Add(c + (n - u - w) * h);
                    verts.Add(c + (n + u - w) * h);
                    for (int q = 0; q < 4; q++) { norms.Add(n); cols.Add(col); }
                    idx.Add(start); idx.Add(start + 1); idx.Add(start + 2);
                    idx.Add(start); idx.Add(start + 2); idx.Add(start + 3);
                }
            }

            m_VoxelMesh = new Mesh { name = "Monkey voxels", indexFormat = IndexFormat.UInt32 };
            m_VoxelMesh.MarkDynamic();
            m_VoxelMesh.SetVertices(verts);
            m_VoxelMesh.SetNormals(norms);
            m_VoxelMesh.SetColors(cols);
            m_VoxelMesh.SetTriangles(idx, 0);
            m_VoxelMesh.RecalculateBounds();
            var bb = m_VoxelMesh.bounds; bb.Expand(explodeDistance * 4f); m_VoxelMesh.bounds = bb;
            m_BaseVerts = verts.ToArray();
            m_AnimVerts = new Vector3[m_BaseVerts.Length];

            m_VoxelGO = MakeChild(voxelRoot, "Voxels", m_VoxelMesh, vertexColorMaterial);
            m_VoxelSourceGO = MakeChild(voxelRoot, "Scan (textured)", sourceMesh, texturedMaterial);
            m_VoxelSourceGO.SetActive(!m_ShowVoxels);
        }

        static float EaseInOut(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

        void AnimateVoxels()
        {
            m_T += Time.deltaTime / cycleSeconds;
            float cyc = Mathf.Repeat(m_T, 1f);
            for (int i = 0; i < m_VoxCenters.Length; i++)
            {
                // 0-0.15 hold, 0.15-0.45 explode (bottom first), 0.45-0.6 float, 0.6-0.95 return (top first), 0.95-1 hold
                float d = m_VoxDelay[i];
                float outT = EaseInOut((cyc - 0.15f - d * 0.12f) / 0.22f);
                float backT = EaseInOut((cyc - 0.6f - (1f - d) * 0.12f) / 0.22f);
                float e = outT * (1f - backT);
                Vector3 offset = m_VoxDirs[i] * (explodeDistance * e) + Vector3.up * (Mathf.Sin(cyc * Mathf.PI * 2f + d * 6f) * 0.004f * e);
                Quaternion rot = Quaternion.AngleAxis(e * 220f, m_VoxAxes[i]);
                Vector3 c = m_VoxCenters[i];
                int baseV = i * 24;
                for (int v = 0; v < 24; v++)
                    m_AnimVerts[baseV + v] = c + offset + rot * (m_BaseVerts[baseV + v] - c);
            }
            m_VoxelMesh.SetVertices(m_AnimVerts);
        }

        // ------------------------------------------------------------------ loop + UI
        void Update()
        {
            RTCGHud.PollToggle();
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.oKey.wasPressedThisFrame) { m_ShowBoxes = !m_ShowBoxes; if (m_OctreeLinesGO) m_OctreeLinesGO.SetActive(m_ShowBoxes); }
                if (k.leftBracketKey.wasPressedThisFrame) { maxPointsPerLeaf = Mathf.Max(4, maxPointsPerLeaf / 2); BuildOctree(); }
                if (k.rightBracketKey.wasPressedThisFrame) { maxPointsPerLeaf = Mathf.Min(4096, maxPointsPerLeaf * 2); BuildOctree(); }
                if (k.spaceKey.wasPressedThisFrame) m_Animate = !m_Animate;
                if (k.vKey.wasPressedThisFrame)
                {
                    m_ShowVoxels = !m_ShowVoxels;
                    m_VoxelGO.SetActive(m_ShowVoxels);
                    m_VoxelSourceGO.SetActive(!m_ShowVoxels);
                }
            }
            if (m_Animate && m_ShowVoxels) AnimateVoxels();
        }

        void OnGUI()
        {
            float total = m_Eig[0] + m_Eig[1] + m_Eig[2];
            RTCGHud.Panel("12 NOV · Analysis of 3D objects",
                $"Scan: {m_Verts.Length:N0} vertices, {m_TriCount:N0} triangles",
                "",
                $"<b>A · Octree</b>  ≤{maxPointsPerLeaf} points per leaf → {m_Leaves.Count} leaves, depth {m_MaxDepthReached}",
                "     [ / ] : finer / coarser     O: leaf boxes " + RTCGHud.OnOff(m_ShowBoxes),
                $"<b>B · PCA</b>  λ1 {m_Eig[0] * 1e4f:0.00}  λ2 {m_Eig[1] * 1e4f:0.00}  λ3 {m_Eig[2] * 1e4f:0.00}  (cm²)",
                $"     explained variance {100f * m_Eig[0] / total:0}% / {100f * m_Eig[1] / total:0}% / {100f * m_Eig[2] / total:0}%",
                $"     PCA box {m_ObbExtent.x * 200f:0.0} × {m_ObbExtent.y * 200f:0.0} × {m_ObbExtent.z * 200f:0.0} cm   (red/green/blue = PC1/2/3)",
                $"<b>C · Voxels</b>  {m_VoxCenters.Length:N0} voxels of {voxelSize * 1000f:0.0} mm, coloured from the scan texture",
                "     Space: explode/assemble " + RTCGHud.OnOff(m_Animate) + "     V: voxels / original",
                "",
                "RMB drag: orbit   Scroll: zoom   Middle drag: pan");
            if (m_Cam != null)
            {
                RTCGHud.WorldLabel(m_Cam, octreeRoot.position + Vector3.up * 0.2f, "A · Octree regions");
                RTCGHud.WorldLabel(m_Cam, pcaRoot.position + Vector3.up * 0.2f, "B · PCA axes + box");
                RTCGHud.WorldLabel(m_Cam, voxelRoot.position + Vector3.up * 0.2f, "C · Voxels");
            }
        }
    }
}
