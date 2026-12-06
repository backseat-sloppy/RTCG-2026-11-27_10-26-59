using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace RTCG
{
    // 29 Oct optimisation exercise.
    // Front: the three LOD meshes side by side. Behind: a field of monkeys with LODGroups.
    // Toggle the bools in the Inspector during Play Mode; read FPS and draw calls in the Game view's Stats.
    public class MonkeyOptimizationLab : MonoBehaviour
    {
        public Mesh[] lodMeshes;        // LOD0, LOD1, LOD2
        public Material baseMaterial;   // HDRP Lit monkey material
        public Texture2D diffuse;
        public Texture2D normal;

        public int gridSize = 30;
        public float spacing = 1.1f;
        public float monkeyScale = 6f;
        public float fieldStartZ = 7f;
        public float[] lodScreenHeights = { 0.10f, 0.03f, 0.006f };

        public bool lodOn = true;
        public bool mipmapsOn = true;
        public bool instancingOn = false;
        public bool colourByLod = false;

        static readonly Color[] tints = { new Color(0.45f, 1f, 0.45f), new Color(1f, 0.85f, 0.3f), new Color(1f, 0.4f, 0.35f) };

        Material[] mats = new Material[3];
        Texture2D diffuseNoMips, normalNoMips;
        List<LODGroup> groups = new List<LODGroup>();
        bool srpBatcherWasOn, started;

        void Start()
        {
            srpBatcherWasOn = GraphicsSettings.useScriptableRenderPipelineBatching;
            for (int i = 0; i < 3; i++) mats[i] = new Material(baseMaterial);

            // copies of the textures with only the full size level, no mipmaps
            diffuseNoMips = CopyWithoutMips(diffuse);
            normalNoMips = CopyWithoutMips(normal);

            // the scanned mesh is not centred, so move it to stand on the ground
            Bounds b = lodMeshes[0].bounds;
            Vector3 offset = -new Vector3(b.center.x, b.min.y, b.center.z);

            // front row: LOD0, LOD1, LOD2 next to each other
            for (int l = 0; l < 3; l++)
            {
                var go = new GameObject("LOD" + l);
                go.transform.SetParent(transform, false);
                go.transform.position = new Vector3((l - 1) * 1.2f, 0f, 0f);
                go.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
                go.transform.localScale = Vector3.one * monkeyScale;
                MakeRenderer(go, lodMeshes[l], mats[l], offset);
            }

            // field behind with a LODGroup on every monkey
            var field = new GameObject("Field");
            field.transform.SetParent(transform, false);
            var rng = new System.Random(1);
            float half = (gridSize - 1) * spacing * 0.5f;
            for (int z = 0; z < gridSize; z++)
                for (int x = 0; x < gridSize; x++)
                {
                    var go = new GameObject("Monkey");
                    go.transform.SetParent(field.transform, false);
                    go.transform.position = new Vector3(x * spacing - half, 0f, fieldStartZ + z * spacing);
                    go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                    go.transform.localScale = Vector3.one * monkeyScale;

                    var lods = new LOD[3];
                    for (int l = 0; l < 3; l++)
                    {
                        var child = new GameObject("LOD" + l);
                        child.transform.SetParent(go.transform, false);
                        lods[l] = new LOD(lodScreenHeights[l], new Renderer[] { MakeRenderer(child, lodMeshes[l], mats[l], offset) });
                    }
                    var group = go.AddComponent<LODGroup>();
                    group.SetLODs(lods);
                    group.RecalculateBounds();
                    groups.Add(group);
                }

            started = true;
            Apply();
        }

        // runs when a bool is changed in the Inspector
        void OnValidate()
        {
            if (started) Apply();
        }

        void OnDisable()
        {
            if (started) GraphicsSettings.useScriptableRenderPipelineBatching = srpBatcherWasOn;
        }

        static MeshRenderer MakeRenderer(GameObject go, Mesh mesh, Material mat, Vector3 offset)
        {
            var holder = new GameObject("Mesh");
            holder.transform.SetParent(go.transform, false);
            holder.transform.localPosition = offset;
            holder.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = holder.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            return r;
        }

        static Texture2D CopyWithoutMips(Texture2D src)
        {
            var t = new Texture2D(src.width, src.height, src.graphicsFormat, TextureCreationFlags.None);
            Graphics.CopyTexture(src, 0, 0, t, 0, 0);
            return t;
        }

        void Apply()
        {
            // LOD off = every monkey always uses LOD0
            foreach (var g in groups) g.ForceLOD(lodOn ? -1 : 0);

            // The SRP Batcher overrides GPU instancing, so it has to be off for instancing to happen
            GraphicsSettings.useScriptableRenderPipelineBatching = !instancingOn;

            for (int l = 0; l < 3; l++)
            {
                mats[l].enableInstancing = instancingOn;
                mats[l].SetTexture("_BaseColorMap", mipmapsOn ? diffuse : diffuseNoMips);
                mats[l].SetTexture("_NormalMap", mipmapsOn ? normal : normalNoMips);
                mats[l].SetColor("_BaseColor", colourByLod ? tints[l] : Color.white);
            }
        }
    }
}
