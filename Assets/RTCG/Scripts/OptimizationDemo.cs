using System.Collections.Generic;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace RTCG
{
    /// <summary>
    /// 29 OCT — Real-time optimisation. Two techniques on a field of monkeys:
    ///   1. GPU instancing   (Graphics.RenderMeshInstanced vs one GameObject per monkey)
    ///   2. Level of detail  (LODGroup with decimated meshes / the same LOD rule done on the CPU for instances)
    /// Numbers come from Unity's ProfilerRecorder render counters plus a smoothed FPS counter.
    /// </summary>
    public class OptimizationDemo : MonoBehaviour
    {
        public enum Mode { GameObjects, GameObjectsWithLOD, GPUInstancing, GPUInstancingWithLOD }

        [Header("Assets")]
        public Mesh[] lodMeshes;                 // 0 = full scan, 1 = medium, 2 = low
        public Material material;                // HDRP/Lit with GPU instancing enabled
        public Material[] lodTintMaterials;      // same material tinted per LOD level (debug view)

        [Header("Field")]
        public int gridSize = 30;
        public float spacing = 0.9f;
        public float monkeyScale = 3f;
        public float monkeyHeight = 0.42f;        // world height of one monkey at monkeyScale (for LOD maths)
        public Vector3 meshOffset;                // moves the scan so its base sits at the origin
        public float[] lodScreenHeights = { 0.12f, 0.035f, 0.004f };  // LOD0, LOD1, LOD2 (below last = culled)

        [Header("Camera")]
        public OrbitCamera orbit;

        public Mode mode = Mode.GameObjects;
        bool m_Tint;
        bool m_Fly = true;

        readonly List<GameObject> m_Spawned = new List<GameObject>();
        Matrix4x4[] m_Matrices = new Matrix4x4[0];   // instance matrices (include the mesh offset)
        Matrix4x4[] m_Roots = new Matrix4x4[0];      // per-monkey TRS without the offset (for GameObjects)
        int[] m_TriCounts = new int[3];
        readonly List<Matrix4x4>[] m_Buckets = { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() };
        readonly Matrix4x4[] m_Chunk = new Matrix4x4[1023];
        int[] m_LodCounts = new int[4];
        GameObject m_FieldRoot;
        Camera m_Cam;

        ProfilerRecorder m_DrawCalls, m_SetPass, m_Batches, m_Tris, m_Verts;
        readonly FpsCounter m_Fps = new FpsCounter();

        void OnEnable()
        {
            m_DrawCalls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
            m_SetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            m_Batches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            m_Tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            m_Verts = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Vertices Count");
        }

        void OnDisable()
        {
            m_DrawCalls.Dispose(); m_SetPass.Dispose(); m_Batches.Dispose(); m_Tris.Dispose(); m_Verts.Dispose();
        }

        void Start()
        {
            m_Cam = Camera.main;
            for (int i = 0; i < lodMeshes.Length && i < 3; i++)
                m_TriCounts[i] = (int)(lodMeshes[i].GetIndexCount(0) / 3);
            Rebuild();
        }

        void Rebuild()
        {
            if (m_FieldRoot != null) Destroy(m_FieldRoot);
            m_Spawned.Clear();

            int n = gridSize * gridSize;
            m_Matrices = new Matrix4x4[n];
            m_Roots = new Matrix4x4[n];
            var rng = new System.Random(1234);
            float half = (gridSize - 1) * spacing * 0.5f;
            int idx = 0;
            for (int z = 0; z < gridSize; z++)
                for (int x = 0; x < gridSize; x++)
                {
                    var pos = new Vector3(x * spacing - half, 0f, z * spacing - half);
                    var rot = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    float s = monkeyScale * (0.85f + 0.3f * (float)rng.NextDouble());
                    // root TRS * offset so the scan's base is at y = 0
                    m_Roots[idx] = Matrix4x4.TRS(pos, rot, Vector3.one * s);
                    m_Matrices[idx] = m_Roots[idx] * Matrix4x4.Translate(meshOffset);
                    idx++;
                }

            if (mode == Mode.GameObjects || mode == Mode.GameObjectsWithLOD)
            {
                m_FieldRoot = new GameObject("Field (GameObjects)");
                for (int i = 0; i < n; i++) m_Spawned.Add(SpawnGameObject(i));
            }
            if (orbit != null)
            {
                orbit.target = new Vector3(0f, 0.2f, 0f);
                orbit.distance = Mathf.Max(6f, half * 1.4f);
            }
        }

        GameObject SpawnGameObject(int i)
        {
            Matrix4x4 m = m_Roots[i];
            var go = new GameObject("Monkey_" + i);
            go.transform.SetParent(m_FieldRoot.transform, false);
            go.transform.SetPositionAndRotation(m.GetColumn(3), m.rotation);
            go.transform.localScale = m.lossyScale;

            if (mode == Mode.GameObjects)
            {
                var child = new GameObject("Mesh");
                child.transform.SetParent(go.transform, false);
                child.transform.localPosition = meshOffset;
                AddRenderer(child, lodMeshes[0], CurrentMaterial(0));
            }
            else
            {
                var lods = new LOD[lodMeshes.Length];
                for (int l = 0; l < lodMeshes.Length; l++)
                {
                    var child = new GameObject("LOD" + l);
                    child.transform.SetParent(go.transform, false);
                    child.transform.localPosition = meshOffset;
                    var r = AddRenderer(child, lodMeshes[l], CurrentMaterial(l));
                    lods[l] = new LOD(lodScreenHeights[Mathf.Min(l, lodScreenHeights.Length - 1)], new Renderer[] { r });
                }
                var group = go.AddComponent<LODGroup>();
                group.SetLODs(lods);
                group.RecalculateBounds();
            }
            return go;
        }

        static MeshRenderer AddRenderer(GameObject go, Mesh mesh, Material mat)
        {
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.On;
            return r;
        }

        Material CurrentMaterial(int lod) =>
            m_Tint && lodTintMaterials != null && lod < lodTintMaterials.Length ? lodTintMaterials[lod] : material;

        void ApplyTintToGameObjects()
        {
            foreach (var go in m_Spawned)
            {
                if (go == null) continue;
                var rs = go.GetComponentsInChildren<MeshRenderer>();
                for (int i = 0; i < rs.Length; i++)
                {
                    int lod = mode == Mode.GameObjectsWithLOD ? i : 0;
                    rs[i].sharedMaterial = CurrentMaterial(lod);
                }
            }
        }

        void Update()
        {
            RTCGHud.PollToggle();
            m_Fps.Tick();
            var k = Keyboard.current;
            if (k != null)
            {
                Mode newMode = mode;
                if (k.digit1Key.wasPressedThisFrame) newMode = Mode.GameObjects;
                if (k.digit2Key.wasPressedThisFrame) newMode = Mode.GameObjectsWithLOD;
                if (k.digit3Key.wasPressedThisFrame) newMode = Mode.GPUInstancing;
                if (k.digit4Key.wasPressedThisFrame) newMode = Mode.GPUInstancingWithLOD;
                bool rebuild = newMode != mode;
                mode = newMode;
                if (k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame) { gridSize = Mathf.Min(80, gridSize + 10); rebuild = true; }
                if (k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame) { gridSize = Mathf.Max(10, gridSize - 10); rebuild = true; }
                if (k.tKey.wasPressedThisFrame) { m_Tint = !m_Tint; ApplyTintToGameObjects(); }
                if (k.spaceKey.wasPressedThisFrame) m_Fly = !m_Fly;
                if (rebuild) Rebuild();
            }
            if (orbit != null) orbit.autoRotateSpeed = m_Fly ? 8f : 0f;

            if (mode == Mode.GPUInstancing) DrawInstanced(false);
            else if (mode == Mode.GPUInstancingWithLOD) DrawInstanced(true);
        }

        void DrawInstanced(bool useLod)
        {
            for (int l = 0; l < m_LodCounts.Length; l++) m_LodCounts[l] = 0;
            if (!useLod)
            {
                Submit(lodMeshes[0], CurrentMaterial(0), m_Matrices, m_Matrices.Length);
                m_LodCounts[0] = m_Matrices.Length;
                return;
            }

            // Same rule a LODGroup uses: projected height / screen height → pick a LOD level.
            foreach (var b in m_Buckets) b.Clear();
            Vector3 camPos = m_Cam.transform.position;
            float halfTan = Mathf.Tan(0.5f * m_Cam.fieldOfView * Mathf.Deg2Rad);
            for (int i = 0; i < m_Matrices.Length; i++)
            {
                Vector3 p = m_Roots[i].GetColumn(3) + new Vector4(0f, monkeyHeight * 0.5f, 0f, 0f);
                float dist = Vector3.Distance(camPos, p);
                float relHeight = monkeyHeight / (2f * Mathf.Max(0.01f, dist) * halfTan);
                int lod = 3;
                for (int l = 0; l < lodScreenHeights.Length; l++)
                    if (relHeight >= lodScreenHeights[l]) { lod = l; break; }
                m_LodCounts[lod]++;
                if (lod < 3) m_Buckets[lod].Add(m_Matrices[i]);
            }
            for (int l = 0; l < 3; l++)
                if (m_Buckets[l].Count > 0)
                    Submit(lodMeshes[l], CurrentMaterial(l), m_Buckets[l]);
        }

        void Submit(Mesh mesh, Material mat, Matrix4x4[] data, int count)
        {
            var rp = new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < count; start += 1023)
            {
                int c = Mathf.Min(1023, count - start);
                System.Array.Copy(data, start, m_Chunk, 0, c);
                Graphics.RenderMeshInstanced(rp, mesh, 0, m_Chunk, c);
            }
        }

        void Submit(Mesh mesh, Material mat, List<Matrix4x4> data)
        {
            var rp = new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.On, receiveShadows = true };
            for (int start = 0; start < data.Count; start += 1023)
            {
                int c = Mathf.Min(1023, data.Count - start);
                data.CopyTo(start, m_Chunk, 0, c);
                Graphics.RenderMeshInstanced(rp, mesh, 0, m_Chunk, c);
            }
        }

        static string Fmt(long v) => v >= 1000000 ? (v / 1e6f).ToString("0.00") + " M" : v >= 1000 ? (v / 1e3f).ToString("0.0") + " k" : v.ToString();

        void OnGUI()
        {
            string modeName = mode switch
            {
                Mode.GameObjects => "1  GameObjects (one MeshRenderer each, SRP Batcher)",
                Mode.GameObjectsWithLOD => "2  GameObjects + LODGroup (3 LODs)",
                Mode.GPUInstancing => "3  GPU instancing (RenderMeshInstanced)",
                _ => "4  GPU instancing + LOD (CPU LOD selection)"
            };
            string lodLine = mode == Mode.GPUInstancingWithLOD
                ? $"Instances per LOD:  LOD0 {m_LodCounts[0]}   LOD1 {m_LodCounts[1]}   LOD2 {m_LodCounts[2]}   culled {m_LodCounts[3]}"
                : mode == Mode.GameObjectsWithLOD ? "LOD chosen per object by LODGroup (press T to colour by LOD)" : "All monkeys at full detail (LOD0)";
            RTCGHud.Panel("29 OCT · Optimisation — GPU instancing & LOD",
                $"Mode: <color=#FFD25A>{modeName}</color>",
                $"Monkeys: {gridSize * gridSize}   (LOD0 {m_TriCounts[0]:N0} tris, LOD1 {m_TriCounts[1]:N0}, LOD2 {m_TriCounts[2]:N0})",
                lodLine,
                "",
                $"<b>FPS {m_Fps.Fps:0}</b>  ({m_Fps.Ms:0.0} ms)",
                $"Draw calls {Fmt(m_DrawCalls.LastValue)}   Batches {Fmt(m_Batches.LastValue)}   SetPass {Fmt(m_SetPass.LastValue)}",
                $"Triangles {Fmt(m_Tris.LastValue)}   Vertices {Fmt(m_Verts.LastValue)}",
                "",
                "1-4: mode   +/-: field size   T: tint by LOD " + RTCGHud.OnOff(m_Tint) + "   Space: fly " + RTCGHud.OnOff(m_Fly));
        }
    }
}
