using System;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace RTCG
{
    // 12 Nov - shows the results from Analysis3D/monkey_analysis.py (the "export" step) on the monkey.
    // Keys: 1-8 switch analysis, C = plane cut, S = sphere cut, F1 = hide text.
    public class MeshAnalysisViewer : MonoBehaviour
    {
        public TextAsset data;   // monkey_analysis.bytes
        public TextAsset info;   // monkey_analysis.json
        public Material material;
        public Material lineMaterial;
        public OrbitCamera orbit;

        [Serializable] class ModeInfo { public string name, unit; public float min, max; }
        [Serializable] class Info { public ModeInfo[] modes; }

        // key 1 = texture, keys 2-8 = the colour sets in the file (index 6 is the vertex colour)
        string[] titles = { "Textured scan", "Aspect ratio", "Smallest angle", "Triangle area",
                            "Mean curvature", "Difference of Normals", "DoN top 15%", "Colour space (RGB cube)" };

        Info m_Info;
        Color32[][] m_Colours;
        Texture2D[] m_Ramps;
        Mesh m_Mesh;
        GameObject m_Cube;
        Bounds m_Bounds;
        int m_Mode;
        bool m_Plane, m_Sphere;
        float m_MorphTime;

        void Start()
        {
            material = new Material(material);   // copy so play mode does not change the asset
            m_Info = JsonUtility.FromJson<Info>(info.text);
            LoadMesh();
            MakeCube();
            SetMode(0);
        }

        void LoadMesh()
        {
            var r = new BinaryReader(new MemoryStream(data.bytes));
            r.ReadInt32();   // header "MAN1"
            int n = r.ReadInt32();
            int modes = r.ReadInt32();

            // Python/OBJ is right handed, Unity is left handed -> flip x (and the triangle order below)
            var pos = new Vector3[n];
            for (int i = 0; i < n; i++) pos[i] = new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            var uv = new Vector2[n];
            for (int i = 0; i < n; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
            var normals = new Vector3[n];
            for (int i = 0; i < n; i++) normals[i] = new Vector3(-r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

            m_Colours = new Color32[modes][];
            for (int m = 0; m < modes; m++)
            {
                byte[] b = r.ReadBytes(n * 3);
                m_Colours[m] = new Color32[n];
                for (int i = 0; i < n; i++) m_Colours[m][i] = new Color32(b[i * 3], b[i * 3 + 1], b[i * 3 + 2], 255);
            }
            m_Ramps = new Texture2D[modes];
            for (int m = 0; m < modes; m++)
            {
                byte[] b = r.ReadBytes(256 * 3);
                m_Ramps[m] = new Texture2D(256, 1);
                for (int i = 0; i < 256; i++) m_Ramps[m].SetPixel(i, 0, new Color32(b[i * 3], b[i * 3 + 1], b[i * 3 + 2], 255));
                m_Ramps[m].Apply();
            }

            // put the monkey on the ground at the origin
            var bounds = new Bounds(pos[0], Vector3.zero);
            foreach (var p in pos) bounds.Encapsulate(p);
            Vector3 offset = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            for (int i = 0; i < n; i++) pos[i] += offset;
            m_Bounds = new Bounds(bounds.center + offset, bounds.size);

            // triangles (reversed because of the x flip) and the RGB cube position for the morph
            var tris = new int[n];
            var cubePos = new Vector3[n];
            Vector3 cubeCorner = m_Bounds.center - Vector3.one * 0.08f;
            Color32[] rgb = m_Colours[6];
            for (int t = 0; t < n; t += 3)
            {
                tris[t] = t; tris[t + 1] = t + 2; tris[t + 2] = t + 1;
                Vector3 centre = (pos[t] + pos[t + 1] + pos[t + 2]) / 3;
                for (int k = 0; k < 3; k++)
                {
                    Color32 c = rgb[t + k];
                    // R to the right (camera looks down -z, so right is -x), G up, B towards the camera
                    Vector3 target = cubeCorner + new Vector3(1 - c.r / 255f, c.g / 255f, c.b / 255f) * 0.16f;
                    cubePos[t + k] = target + (pos[t + k] - centre) * 0.35f;
                }
            }

            m_Mesh = new Mesh();
            m_Mesh.indexFormat = IndexFormat.UInt32;
            m_Mesh.vertices = pos;
            m_Mesh.normals = normals;
            m_Mesh.uv = uv;
            m_Mesh.SetUVs(2, cubePos);
            m_Mesh.triangles = tris;
            m_Mesh.bounds = new Bounds(m_Bounds.center, Vector3.one * 0.3f);   // big enough for the cube too

            var monkey = new GameObject("Monkey");
            monkey.AddComponent<MeshFilter>().mesh = m_Mesh;
            monkey.AddComponent<MeshRenderer>().material = material;
        }

        // simple line cube for the RGB colour space
        void MakeCube()
        {
            Vector3 o = m_Bounds.center - Vector3.one * 0.08f;
            var verts = new Vector3[8];
            var cols = new Color[8];
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3(i & 1, (i >> 1) & 1, (i >> 2) & 1);
                verts[i] = o + p * 0.16f;
                cols[i] = new Color(1 - p.x, p.y, p.z);   // corner colour = its RGB value
            }
            int[] lines = { 0,1, 2,3, 4,5, 6,7, 0,2, 1,3, 4,6, 5,7, 0,4, 1,5, 2,6, 3,7 };
            var mesh = new Mesh { vertices = verts, colors = cols };
            mesh.SetUVs(2, verts);
            mesh.SetIndices(lines, MeshTopology.Lines, 0);
            m_Cube = new GameObject("RGB cube");
            m_Cube.AddComponent<MeshFilter>().mesh = mesh;
            m_Cube.AddComponent<MeshRenderer>().material = lineMaterial;
            m_Cube.SetActive(false);
        }

        void SetMode(int mode)
        {
            m_Mode = mode;
            int colourSet = mode == 0 || mode == 7 ? 6 : mode - 1;
            m_Mesh.colors32 = m_Colours[colourSet];
            material.SetFloat("_UseTexture", mode == 0 ? 1 : 0);
            m_MorphTime = 0;
            if (mode == 7) m_Plane = m_Sphere = false;
        }

        void Update()
        {
            RTCGHud.PollToggle();
            var k = Keyboard.current;
            Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8 };
            for (int i = 0; i < keys.Length; i++)
                if (k[keys[i]].wasPressedThisFrame) SetMode(i);
            if (k.cKey.wasPressedThisFrame) { m_Plane = !m_Plane; if (m_Mode == 7) SetMode(0); }
            if (k.sKey.wasPressedThisFrame) { m_Sphere = !m_Sphere; if (m_Mode == 7) SetMode(0); }

            // plane goes up and down through the monkey
            float h = Mathf.Lerp(m_Bounds.min.y, m_Bounds.max.y, 0.5f + 0.5f * Mathf.Cos(Time.time * 0.45f));
            material.SetFloat("_PlaneOn", m_Plane ? 1 : 0);
            material.SetFloat("_PlaneHeight", h);

            // sphere moves in a circle through the body
            float a = Time.time * 0.7f;
            Vector3 c = m_Bounds.center + new Vector3(Mathf.Cos(a) * 0.035f, Mathf.Sin(Time.time * 1.1f) * 0.04f, Mathf.Sin(a) * 0.035f);
            material.SetFloat("_SphereOn", m_Sphere ? 1 : 0);
            material.SetVector("_SphereCenter", c);

            // colour space: go back and forth between the monkey and the cube
            float morph = 0;
            if (m_Mode == 7)
            {
                m_MorphTime += Time.deltaTime;
                morph = Mathf.Clamp01(Mathf.PingPong(m_MorphTime * 0.35f, 1.6f) - 0.3f);
            }
            material.SetFloat("_Morph", morph);
            m_Cube.SetActive(morph > 0.05f);
        }

        void OnGUI()
        {
            RTCGHud.Panel("12 Nov - Analysis of 3D objects: " + titles[m_Mode],
                "1 texture  2 aspect ratio  3 smallest angle  4 area  5 curvature  6 DoN  7 DoN top 15%  8 colour space",
                "C plane cut " + RTCGHud.OnOff(m_Plane) + "   S sphere cut " + RTCGHud.OnOff(m_Sphere));
            if (!RTCGHud.Visible || m_Mode == 0 || m_Mode == 7) return;

            // colour bar
            var mode = m_Info.modes[m_Mode - 1];
            float y = Screen.height - 60;
            GUI.Label(new Rect(20, y - 22, 500, 20), mode.name + " (" + mode.unit + ")");
            GUI.DrawTexture(new Rect(20, y, 300, 14), m_Ramps[m_Mode - 1]);
            GUI.Label(new Rect(20, y + 16, 100, 20), mode.min.ToString("0.##"));
            GUI.Label(new Rect(290, y + 16, 100, 20), mode.max.ToString("0.##"));
        }
    }
}
