#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

namespace RTCG.EditorTools
{
    /// <summary>
    /// Builds every RTCG exercise scene for the scanned monkey (Tools > RTCG).
    /// All scenes, materials, volume profiles and generated meshes live under Assets/RTCG.
    /// </summary>
    [InitializeOnLoad]
    public static class RTCGSceneBuilder
    {
        const string Root = "Assets/RTCG";
        const string MatDir = Root + "/Materials";
        const string GenDir = Root + "/Generated";
        const string ProfDir = Root + "/Profiles";
        const string SceneDir = Root + "/Scenes";
        const string HdriDir = Root + "/HDRI";
        const string ModelPath = "Assets/Monkey/Monkey.obj";
        const string PrefabPath = "Assets/Monkey/Monkey.prefab";
        const string MonkeyMatPath = "Assets/Monkey/Monkey_Mat.mat";
        const string DiffusePath = "Assets/Monkey/tex_u1_v1_diffuse.jpg";
        const string ShaderGraphMatPath = Root + "/ShaderGraph/Hologram.mat";

        public static readonly string[] SceneNames =
        {
            "01_ProductPhoto_17Sep",
            "02_CameraGallery_24Sep",
            "03_ShaderGraph_08Oct",
            "04_CodeShaders_15Oct",
            "05_Optimization_29Oct",
            "06_IBL_05Nov",
            "07_MeshAnalysis_12Nov",
        };

        static string ScenePath(int i) => $"{SceneDir}/{SceneNames[i]}.unity";

        static RTCGSceneBuilder()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath(0)) == null &&
                    AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) != null)
                    BuildAll();
            };
        }

        // =================================================================== menu
        [MenuItem("Tools/RTCG/Build All Scenes", priority = 0)]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                for (int i = 0; i < SceneNames.Length; i++)
                {
                    EditorUtility.DisplayProgressBar("RTCG", "Building " + SceneNames[i], (float)i / SceneNames.Length);
                    BuildScene(i);
                }
            }
            finally { EditorUtility.ClearProgressBar(); }
            EditorBuildSettings.scenes = Enumerable.Range(0, SceneNames.Length)
                .Select(i => new EditorBuildSettingsScene(ScenePath(i), true)).ToArray();
            AssetDatabase.SaveAssets();
            EditorSceneManager.OpenScene(ScenePath(0));
            Debug.Log("[RTCG] All scenes built in " + SceneDir);
        }

        [MenuItem("Tools/RTCG/Rebuild Scene/01 Product photo (17 Sep)")] static void B0() => BuildAndOpen(0);
        [MenuItem("Tools/RTCG/Rebuild Scene/02 Camera gallery (24 Sep)")] static void B1() => BuildAndOpen(1);
        [MenuItem("Tools/RTCG/Rebuild Scene/03 Shader Graph (8 Oct)")] static void B2() => BuildAndOpen(2);
        [MenuItem("Tools/RTCG/Rebuild Scene/04 Code shaders (15 Oct)")] static void B3() => BuildAndOpen(3);
        [MenuItem("Tools/RTCG/Rebuild Scene/05 Optimisation (29 Oct)")] static void B4() => BuildAndOpen(4);
        [MenuItem("Tools/RTCG/Rebuild Scene/06 IBL (5 Nov)")] static void B5() => BuildAndOpen(5);
        [MenuItem("Tools/RTCG/Rebuild Scene/07 Mesh analysis (12 Nov)")] static void B6() => BuildAndOpen(6);

        static void BuildAndOpen(int i)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            BuildScene(i);
            EditorSceneManager.OpenScene(ScenePath(i));
        }

        static void BuildScene(int i)
        {
            PrepareAssets();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            switch (i)
            {
                case 0: BuildProductPhoto(); break;
                case 1: BuildGallery(); break;
                case 2: BuildShaderGraphScene(); break;
                case 3: BuildCodeShaders(); break;
                case 4: BuildOptimization(); break;
                case 5: BuildIBL(); break;
                case 6: BuildMeshAnalysis(); break;
            }
            Directory.CreateDirectory(SceneDir);
            EditorSceneManager.SaveScene(scene, ScenePath(i));
        }

        // =================================================================== shared assets
        static Texture2D s_ColorCopy;
        static Mesh[] s_Lods;

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        static void PrepareAssets()
        {
            EnsureFolder(MatDir); EnsureFolder(GenDir); EnsureFolder(ProfDir); EnsureFolder(SceneDir);

            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
                MonkeySetup.BuildPrefab();

            var mi = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
            if (mi != null && !mi.isReadable) { mi.isReadable = true; mi.SaveAndReimport(); }

            foreach (var guid in AssetDatabase.FindAssets("t:Texture", new[] { HdriDir }))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                if (ti != null && ti.textureShape != TextureImporterShape.TextureCube)
                {
                    ti.textureShape = TextureImporterShape.TextureCube;
                    ti.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                    ti.mipmapEnabled = true;
                    ti.maxTextureSize = 2048;
                    ti.textureCompression = TextureImporterCompression.CompressedHQ;
                    ti.SaveAndReimport();
                }
            }

            s_ColorCopy = MakeReadableColorCopy();
            s_Lods = MakeLods();
        }

        static Mesh SourceMesh() =>
            AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<Mesh>().First();

        static GameObject MonkeyPrefab() => AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        static Material MonkeyMat() => AssetDatabase.LoadAssetAtPath<Material>(MonkeyMatPath);
        static Texture2D Diffuse() => AssetDatabase.LoadAssetAtPath<Texture2D>(DiffusePath);

        /// <summary>The 8K scan texture is compressed (not CPU readable); make a 1K readable copy for voxel colours.</summary>
        static Texture2D MakeReadableColorCopy()
        {
            string path = GenDir + "/MonkeyColors_1k.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;
            var big = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            big.LoadImage(File.ReadAllBytes(DiffusePath));
            const int n = 1024;
            var small = new Texture2D(n, n, TextureFormat.RGBA32, false);
            var px = new Color[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    px[y * n + x] = big.GetPixelBilinear((x + 0.5f) / n, (y + 0.5f) / n);
            small.SetPixels(px);
            small.Apply();
            File.WriteAllBytes(path, small.EncodeToPNG());
            Object.DestroyImmediate(big);
            Object.DestroyImmediate(small);
            AssetDatabase.ImportAsset(path);
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            ti.isReadable = true;
            ti.mipmapEnabled = false;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------- LOD generation: vertex clustering ----------
        static Mesh[] MakeLods()
        {
            var src = SourceMesh();
            var lod1 = LoadOrMakeLod(src, 0.0035f, GenDir + "/Monkey_LOD1.asset");
            var lod2 = LoadOrMakeLod(src, 0.011f, GenDir + "/Monkey_LOD2.asset");
            return new[] { src, lod1, lod2 };
        }

        static Mesh LoadOrMakeLod(Mesh src, float cell, string path)
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (m != null) return m;
            m = Decimate(src, cell);
            m.name = Path.GetFileNameWithoutExtension(path);
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>
        /// Vertex clustering: snap vertices to a grid of size <paramref name="cell"/>, merge all
        /// vertices in a cell into one (average position, first UV), and drop collapsed triangles.
        /// </summary>
        static Mesh Decimate(Mesh src, float cell)
        {
            Vector3[] v = src.vertices;
            Vector2[] uv = src.uv;
            int[] tris = src.triangles;
            var map = new int[v.Length];
            var cells = new Dictionary<Vector3Int, int>();
            var sum = new List<Vector3>();
            var count = new List<int>();
            var nuv = new List<Vector2>();
            for (int i = 0; i < v.Length; i++)
            {
                var key = new Vector3Int(Mathf.FloorToInt(v[i].x / cell), Mathf.FloorToInt(v[i].y / cell), Mathf.FloorToInt(v[i].z / cell));
                if (!cells.TryGetValue(key, out int id))
                {
                    id = sum.Count; cells[key] = id;
                    sum.Add(Vector3.zero); count.Add(0); nuv.Add(uv.Length > 0 ? uv[i] : Vector2.zero);
                }
                sum[id] += v[i]; count[id]++;
                map[i] = id;
            }
            var nv = new Vector3[sum.Count];
            for (int i = 0; i < nv.Length; i++) nv[i] = sum[i] / count[i];
            var nt = new List<int>(tris.Length);
            var seen = new HashSet<long>();
            for (int t = 0; t < tris.Length; t += 3)
            {
                int a = map[tris[t]], b = map[tris[t + 1]], c = map[tris[t + 2]];
                if (a == b || b == c || a == c) continue;
                int lo = Mathf.Min(a, Mathf.Min(b, c)), hi = Mathf.Max(a, Mathf.Max(b, c)), mid = a + b + c - lo - hi;
                long key = ((long)lo * 1000003L + mid) * 1000003L + hi;
                if (!seen.Add(key)) continue;
                nt.Add(a); nt.Add(b); nt.Add(c);
            }
            var m = new Mesh { indexFormat = nv.Length > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.vertices = nv;
            m.uv = nuv.ToArray();
            m.triangles = nt.ToArray();
            m.RecalculateNormals();
            m.RecalculateTangents();
            m.RecalculateBounds();
            return m;
        }

        // ---------- materials ----------
        static Material LoadOrCreate(string name, Shader shader)
        {
            string path = $"{MatDir}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            m.shader = shader;
            return m;
        }

        static Material Lit(string name, Color color, float smoothness, float metallic = 0f, bool doubleSided = false, Texture baseMap = null)
        {
            var m = LoadOrCreate(name, Shader.Find("HDRP/Lit"));
            m.SetColor("_BaseColor", color);
            if (baseMap != null) m.SetTexture("_BaseColorMap", baseMap);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_DoubleSidedEnable", doubleSided ? 1f : 0f);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Emissive(string name, Color color, float nits)
        {
            var m = Lit(name, Color.black, 0.2f);
            HDMaterial.SetUseEmissiveIntensity(m, false);
            HDMaterial.SetEmissiveColor(m, color * nits);
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material MonkeyVariant(string name, Color tint, float smoothness, float metallic, bool keepTexture)
        {
            var baseMat = MonkeyMat();
            var m = LoadOrCreate(name, Shader.Find("HDRP/Lit"));
            m.CopyPropertiesFromMaterial(baseMat);
            if (!keepTexture) m.SetTexture("_BaseColorMap", null);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smoothness);
            m.SetFloat("_Metallic", metallic);
            m.enableInstancing = true;
            HDMaterial.ValidateMaterial(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Custom(string name, string shaderName)
        {
            var m = LoadOrCreate(name, Shader.Find(shaderName));
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", Diffuse());
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------- volume profiles ----------
        static VolumeProfile NewProfile(string name)
        {
            string path = $"{ProfDir}/{name}.asset";
            AssetDatabase.DeleteAsset(path);
            var p = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(p, path);
            return p;
        }

        static T Add<T>(VolumeProfile p) where T : VolumeComponent
        {
            var c = p.Add<T>(false);
            c.name = typeof(T).Name;
            AssetDatabase.AddObjectToAsset(c, p);
            return c;
        }

        static Volume MakeVolume(VolumeProfile p)
        {
            EditorUtility.SetDirty(p);
            AssetDatabase.SaveAssets();
            var go = new GameObject("Global Volume");
            var v = go.AddComponent<Volume>();
            v.isGlobal = true;
            v.priority = 10;
            v.sharedProfile = p;
            return v;
        }

        static void NoSky(VolumeProfile p)
        {
            var ve = Add<VisualEnvironment>(p);
            ve.skyType.Override(0);                              // no sky → no ambient: every light is placed by hand
            ve.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            Add<Fog>(p).enabled.Override(false);
        }

        static void Grade(VolumeProfile p, float bloom = 0.15f, float vignette = 0.25f)
        {
            Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
            var b = Add<Bloom>(p); b.intensity.Override(bloom); b.scatter.Override(0.65f);
            var v = Add<Vignette>(p); v.intensity.Override(vignette); v.smoothness.Override(0.45f);
        }

        static Exposure AutoExposure(VolumeProfile p, float compensation = 0f)
        {
            var e = Add<Exposure>(p);
            e.mode.Override(ExposureMode.Automatic);
            e.meteringMode.Override(MeteringMode.CenterWeighted);
            e.limitMin.Override(-6f);
            e.limitMax.Override(18f);
            e.compensation.Override(compensation);
            e.adaptationMode.Override(AdaptationMode.Progressive);
            e.adaptationSpeedDarkToLight.Override(1.5f);
            e.adaptationSpeedLightToDark.Override(1.0f);
            return e;
        }

        static void FixedExposure(VolumeProfile p, float ev)
        {
            var e = Add<Exposure>(p);
            e.mode.Override(ExposureMode.Fixed);
            e.fixedExposure.Override(ev);
        }

        static void ShadowDistance(VolumeProfile p, float metres) =>
            Add<HDShadowSettings>(p).maxShadowDistance.Override(metres);

        // ---------- scene objects ----------
        static Camera MakeCamera(Vector3 pos, Vector3 lookAt, float fov = 40f, float near = 0.01f)
        {
            var go = new GameObject("Main Camera") { tag = "MainCamera" };
            go.transform.position = pos;
            go.transform.rotation = Quaternion.LookRotation(lookAt - pos);
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = fov;
            cam.nearClipPlane = near;
            cam.farClipPlane = 500f;
            var hd = go.AddComponent<HDAdditionalCameraData>();
            hd.antialiasing = HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
            go.AddComponent<AudioListener>();
            go.AddComponent<RTCG.PictorialCapture>();
            return cam;
        }

        static OrbitCamera AddOrbit(Camera cam, Vector3 target, float autoRotate = 0f)
        {
            var o = cam.gameObject.AddComponent<OrbitCamera>();
            Vector3 d = cam.transform.position - target;
            o.target = target;
            o.distance = d.magnitude;
            o.yaw = Mathf.Atan2(-d.x, -d.z) * Mathf.Rad2Deg;
            o.pitch = Mathf.Asin(d.y / d.magnitude) * Mathf.Rad2Deg;
            o.minDistance = 0.05f;
            o.autoRotateSpeed = autoRotate;
            return o;
        }

        static Light MakeLight(string name, Transform parent, LightType type, Vector3 pos, Vector3 lookAt, float kelvin = 6500f)
        {
            var go = new GameObject(name);
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            Vector3 dir = lookAt - pos;
            go.transform.rotation = Quaternion.LookRotation(dir.sqrMagnitude > 1e-6f ? dir : Vector3.down);
            var l = go.AddComponent<Light>();
            l.type = type;
            var hd = go.AddComponent<HDAdditionalLightData>();
            HDAdditionalLightData.InitDefaultHDAdditionalLightData(hd);
            l.useColorTemperature = true;
            l.colorTemperature = kelvin;
            l.color = Color.white;
            l.shadows = LightShadows.Soft;
            return l;
        }

        /// <summary>HDRP stores intensity in candela (punctual) / nits (area) / lux (directional); convert from lumen.</summary>
        static void SetLumen(Light l, float lumen)
        {
            l.lightUnit = LightUnit.Lumen;
            switch (l.type)
            {
                case LightType.Point:
                case LightType.Spot:
                    l.enableSpotReflector = false;
                    l.intensity = lumen / (4f * Mathf.PI);
                    break;
                case LightType.Rectangle:
                    l.intensity = lumen / (Mathf.PI * Mathf.Max(1e-4f, l.areaSize.x * l.areaSize.y));
                    break;
                case LightType.Disc:
                    l.intensity = lumen / (Mathf.PI * Mathf.PI * Mathf.Max(1e-4f, l.areaSize.x * l.areaSize.x));
                    break;
                default:
                    l.intensity = lumen;
                    break;
            }
        }

        static Light Directional(string name, Transform parent, Vector3 eulerDeg, float lux, float kelvin = 5500f)
        {
            var l = MakeLight(name, parent, LightType.Directional, Vector3.zero, Vector3.forward, kelvin);
            l.transform.rotation = Quaternion.Euler(eulerDeg);
            l.lightUnit = LightUnit.Lux;
            l.intensity = lux;
            return l;
        }

        static Light Point(string name, Transform parent, Vector3 pos, float lumen, Color color, float range = 10f)
        {
            var l = MakeLight(name, parent, LightType.Point, pos, pos + Vector3.down);
            l.useColorTemperature = false;
            l.color = color;
            l.range = range;
            SetLumen(l, lumen);
            return l;
        }

        static Light Spot(string name, Transform parent, Vector3 pos, Vector3 lookAt, float lumen, float angle, float kelvin = 4000f, float range = 15f)
        {
            var l = MakeLight(name, parent, LightType.Spot, pos, lookAt, kelvin);
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.5f;
            l.range = range;
            SetLumen(l, lumen);
            return l;
        }

        static Light Rect(string name, Transform parent, Vector3 pos, Vector3 lookAt, Vector2 size, float lumen, float kelvin = 5600f)
        {
            var l = MakeLight(name, parent, LightType.Rectangle, pos, lookAt, kelvin);
            l.areaSize = size;
            l.range = 20f;
            l.shadows = LightShadows.Soft;
            SetLumen(l, lumen);
            return l;
        }

        static GameObject Prim(PrimitiveType type, string name, Vector3 pos, Vector3 scale, Material mat, Transform parent = null)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        static GameObject Monkey(string name, Vector3 pos, float yaw, float scale = 1f, Material mat = null, Transform parent = null)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(MonkeyPrefab());
            go.name = name;
            if (parent != null) go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = Vector3.one * scale;
            if (mat != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterial = mat;
            return go;
        }

        static float MonkeyHeight() => SourceMesh().bounds.size.y;

        /// <summary>Seamless photo backdrop: floor that curves up into a wall (a "cyclorama").</summary>
        static Mesh Cyclorama(float width, float floorDepth, float radius, float height)
        {
            string path = GenDir + $"/Cyclorama_{width:0.0}x{height:0.0}.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;
            var profile = new List<Vector2>();                          // (z, y)
            for (int i = 0; i <= 8; i++) profile.Add(new Vector2(-floorDepth + floorDepth * i / 8f, 0f));
            for (int i = 1; i <= 24; i++)
            {
                float t = i / 24f * Mathf.PI * 0.5f;
                profile.Add(new Vector2(radius * Mathf.Sin(t), radius - radius * Mathf.Cos(t)));
            }
            for (int i = 1; i <= 8; i++) profile.Add(new Vector2(radius, radius + (height - radius) * i / 8f));
            int across = 12;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            for (int p = 0; p < profile.Count; p++)
                for (int a = 0; a <= across; a++)
                {
                    float x = -width * 0.5f + width * a / across;
                    verts.Add(new Vector3(x, profile[p].y, profile[p].x));
                    uvs.Add(new Vector2((float)a / across, (float)p / (profile.Count - 1)));
                }
            int row = across + 1;
            for (int p = 0; p < profile.Count - 1; p++)
                for (int a = 0; a < across; a++)
                {
                    int i0 = p * row + a, i1 = i0 + 1, i2 = i0 + row, i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            var m = new Mesh { name = "Cyclorama" };
            m.SetVertices(verts); m.SetUVs(0, uvs); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        static GameObject MeshObject(string name, Mesh mesh, Material mat, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.position = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            return go;
        }

        // =================================================================== 01 — 17 SEP product photo
        static void BuildProductPhoto()
        {
            var p = NewProfile("01_ProductPhoto");
            NoSky(p);
            AutoExposure(p, 0.3f);
            Grade(p, 0.12f, 0.3f);
            ShadowDistance(p, 4f);
            MakeVolume(p);

            var backdropMat = Lit("Backdrop_WarmGrey", new Color(0.62f, 0.58f, 0.54f), 0.25f, 0f, true);
            var plinthMat = Lit("Plinth_Black", new Color(0.04f, 0.04f, 0.045f), 0.75f);
            MeshObject("Backdrop (cyclorama)", Cyclorama(2.4f, 1.2f, 0.45f, 1.4f), backdropMat, new Vector3(0f, 0f, 0.15f));
            Prim(PrimitiveType.Cylinder, "Plinth", new Vector3(0f, 0.03f, 0f), new Vector3(0.24f, 0.03f, 0.24f), plinthMat);

            var turntable = new GameObject("Turntable").transform;
            turntable.position = new Vector3(0f, 0.06f, 0f);
            Monkey("Monkey", turntable.position, 200f, 1f, null, turntable);

            float h = MonkeyHeight();
            Vector3 subject = new Vector3(0f, 0.06f + h * 0.5f, 0f);

            var cam = MakeCamera(new Vector3(0.12f, 0.16f, -0.62f), subject, 32f);
            AddOrbit(cam, subject);

            var rigs = new GameObject("Lighting Setups").transform;
            var s1 = new GameObject("1 Three-point (area lights)").transform; s1.SetParent(rigs);
            Rect("Key softbox", s1, new Vector3(-0.42f, 0.42f, -0.32f), subject, new Vector2(0.45f, 0.6f), 2500f, 5200f);
            Rect("Fill panel", s1, new Vector3(0.55f, 0.2f, -0.35f), subject, new Vector2(0.8f, 0.8f), 500f, 6200f);
            Spot("Rim spot", s1, new Vector3(0.25f, 0.45f, 0.45f), subject + Vector3.up * 0.04f, 900f, 35f, 4800f, 3f);

            var s2 = new GameObject("2 Hard sun (directional)").transform; s2.SetParent(rigs);
            Directional("Sun", s2, new Vector3(28f, 55f, 0f), 2500f, 4300f);
            Rect("Bounce card", s2, new Vector3(-0.45f, 0.12f, -0.2f), subject, new Vector2(0.5f, 0.4f), 180f, 4300f);

            var s3 = new GameObject("3 Coloured point lights").transform; s3.SetParent(rigs);
            Point("Magenta", s3, new Vector3(-0.3f, 0.2f, -0.12f), 260f, new Color(1f, 0.15f, 0.6f), 2f);
            Point("Cyan", s3, new Vector3(0.3f, 0.22f, -0.05f), 260f, new Color(0.1f, 0.8f, 1f), 2f);
            Point("Top white", s3, new Vector3(0f, 0.45f, 0.1f), 120f, Color.white, 2f);

            var s4 = new GameObject("4 Overhead softbox + rim").transform; s4.SetParent(rigs);
            Rect("Overhead softbox", s4, new Vector3(0f, 0.6f, -0.05f), subject, new Vector2(0.9f, 0.6f), 3500f, 5600f);
            Spot("Back rim", s4, new Vector3(-0.15f, 0.25f, 0.5f), subject, 1200f, 30f, 3200f, 3f);

            var rig = new GameObject("Product Photo Rig").AddComponent<ProductPhotoRig>();
            rig.setups = new[] { s1.gameObject, s2.gameObject, s3.gameObject, s4.gameObject };
            rig.setupNames = new[] { "Three-point: area key + area fill + spot rim", "Hard sun: directional + bounce card", "Coloured point lights", "Overhead softbox + warm rim" };
            rig.setupNotes = new[]
            {
                "Large rectangular area key (5200 K) gives soft shadows; a dim cool fill lifts the shadow side; a spot from behind separates the monkey from the backdrop.",
                "A single directional light = parallel rays and crisp shadows (like the sun). A small area light acts as a white bounce card.",
                "Point lights fall off with 1/r² — note how quickly the colour fades across the backdrop.",
                "Top-down softbox as in food/product photography, with a warm 3200 K spot as rim light."
            };
            rig.turntable = turntable;
        }

        // =================================================================== 02 — 24 SEP gallery
        static void BuildGallery()
        {
            var p = NewProfile("02_CameraGallery");
            NoSky(p);
            AutoExposure(p);
            Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
            var bloom = Add<Bloom>(p); bloom.intensity.Override(0.25f); bloom.threshold.Override(0.5f); bloom.scatter.Override(0.7f);
            var flare = Add<ScreenSpaceLensFlare>(p);
            flare.intensity.Override(0.6f); flare.streaksIntensity.Override(0.6f); flare.streaksLength.Override(0.4f);
            var vig = Add<Vignette>(p); vig.intensity.Override(0.3f); vig.smoothness.Override(0.4f);
            var dof = Add<DepthOfField>(p);
            dof.focusMode.Override(DepthOfFieldMode.Manual);
            dof.nearFocusStart.Override(0.5f); dof.nearFocusEnd.Override(2f);
            dof.farFocusStart.Override(4f); dof.farFocusEnd.Override(9f);
            ShadowDistance(p, 30f);
            var vol = MakeVolume(p);

            var floor = Lit("Gallery_Floor", new Color(0.32f, 0.3f, 0.28f), 0.7f);
            var wall = Lit("Gallery_Wall", new Color(0.82f, 0.8f, 0.77f), 0.2f);
            var ceiling = Lit("Gallery_Ceiling", new Color(0.7f, 0.7f, 0.7f), 0.1f);
            var pedestal = Lit("Gallery_Pedestal", new Color(0.9f, 0.9f, 0.88f), 0.35f);
            var window = Emissive("Gallery_Window_Emissive", new Color(1f, 0.92f, 0.8f), 4000f);

            // room 14 x 4.5 x 8 m, window in the left wall
            var room = new GameObject("Room").transform;
            Prim(PrimitiveType.Cube, "Floor", new Vector3(0, -0.05f, 0), new Vector3(14, 0.1f, 8), floor, room);
            Prim(PrimitiveType.Cube, "Ceiling", new Vector3(0, 4.55f, 0), new Vector3(14, 0.1f, 8), ceiling, room);
            Prim(PrimitiveType.Cube, "Wall back", new Vector3(0, 2.25f, 4.05f), new Vector3(14, 4.5f, 0.1f), wall, room);
            Prim(PrimitiveType.Cube, "Wall front", new Vector3(0, 2.25f, -4.05f), new Vector3(14, 4.5f, 0.1f), wall, room);
            Prim(PrimitiveType.Cube, "Wall right", new Vector3(7.05f, 2.25f, 0), new Vector3(0.1f, 4.5f, 8), wall, room);
            // left wall with a window opening (x = -7)
            Prim(PrimitiveType.Cube, "Wall left A", new Vector3(-7.05f, 2.25f, -2.75f), new Vector3(0.1f, 4.5f, 2.5f), wall, room);
            Prim(PrimitiveType.Cube, "Wall left B", new Vector3(-7.05f, 2.25f, 2.75f), new Vector3(0.1f, 4.5f, 2.5f), wall, room);
            Prim(PrimitiveType.Cube, "Wall left top", new Vector3(-7.05f, 3.9f, 0f), new Vector3(0.1f, 1.2f, 3f), wall, room);
            Prim(PrimitiveType.Cube, "Wall left bottom", new Vector3(-7.05f, 0.4f, 0f), new Vector3(0.1f, 0.8f, 3f), wall, room);
            var win = Prim(PrimitiveType.Quad, "Window (emissive sky)", new Vector3(-7.3f, 2.05f, 0f), new Vector3(3f, 2.5f, 1f), window, room);
            win.transform.rotation = Quaternion.Euler(0f, -90f, 0f);
            Object.DestroyImmediate(win.GetComponent<Collider>());

            // statues on pedestals, alternating materials
            var mats = new[]
            {
                MonkeyMat(),
                MonkeyVariant("Monkey_Marble", new Color(0.92f, 0.9f, 0.86f), 0.7f, 0f, false),
                MonkeyVariant("Monkey_Bronze", new Color(0.55f, 0.36f, 0.2f), 0.62f, 1f, false),
                MonkeyMat(),
                MonkeyVariant("Monkey_Gold", new Color(1f, 0.78f, 0.35f), 0.85f, 1f, false),
            };
            float statueScale = 3.5f;
            float h = MonkeyHeight() * statueScale;
            var targets = new List<Transform>();
            var lights = new GameObject("Lights").transform;
            for (int i = 0; i < 5; i++)
            {
                float x = -4.8f + i * 2.4f;
                Prim(PrimitiveType.Cube, $"Pedestal {i + 1}", new Vector3(x, 0.5f, 1.2f), new Vector3(0.6f, 1f, 0.6f), pedestal, room);
                var m = Monkey($"Statue {i + 1}", new Vector3(x, 1f, 1.2f), 180f + (i - 2) * 18f, statueScale, mats[i]);
                var focus = new GameObject("Focus point").transform;
                focus.SetParent(m.transform, false);
                focus.position = new Vector3(x, 1f + h * 0.5f, 1.2f);
                targets.Add(focus);
                Spot($"Pedestal spot {i + 1}", lights, new Vector3(x, 4.4f, -0.4f), focus.position, 1800f, 28f, 3500f, 8f);
            }

            // "sky": big ceiling area light; "sun": small strong area light outside the window
            Rect("Sky (ceiling area light)", lights, new Vector3(0f, 4.45f, 0f), new Vector3(0f, 0f, 0f), new Vector2(8f, 3f), 30000f, 7000f);
            var sun = Rect("Sun (through window)", lights, new Vector3(-9.5f, 4.2f, -0.6f), new Vector3(-2.5f, 0f, 1.2f), new Vector2(0.5f, 0.5f), 250000f, 4800f);

            var cam = MakeCamera(new Vector3(-1.2f, 1.7f, -2.8f), targets[2].position, 45f, 0.05f);
            var orbit = AddOrbit(cam, targets[2].position);
            orbit.target = targets[0].position;
            orbit.distance = 3.2f;
            orbit.maxDistance = 6f;

            var show = cam.gameObject.AddComponent<CameraShowcase>();
            show.volume = vol;
            show.sunLight = sun;
            show.sunWindow = win.GetComponent<Renderer>();
            show.focusTargets = targets.ToArray();
            show.orbit = orbit;
        }

        // =================================================================== 03 — 8 OCT Shader Graph
        static void BuildShaderGraphScene()
        {
            var p = NewProfile("03_ShaderGraph");
            NoSky(p);
            FixedExposure(p, 0f);
            Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
            var b = Add<Bloom>(p); b.intensity.Override(0.35f); b.scatter.Override(0.7f);
            MakeVolume(p);

            var floorMat = Lit("Dark_Floor", new Color(0.03f, 0.035f, 0.045f), 0.85f);
            Prim(PrimitiveType.Cylinder, "Platform", new Vector3(0, -0.01f, 0), new Vector3(0.5f, 0.01f, 0.5f), floorMat);
            Directional("Key", null, new Vector3(40f, -30f, 0f), 3f, 6500f);

            var sgMat = AssetDatabase.LoadAssetAtPath<Material>(ShaderGraphMatPath);
            var monkey = Monkey("Monkey (Shader Graph material)", Vector3.zero, 200f, 1f, sgMat != null ? sgMat : MonkeyMat());
            var reference = Monkey("Monkey (original, for comparison)", new Vector3(0.28f, 0f, 0.1f), 210f, 1f);

            float h = MonkeyHeight();
            var target = new Vector3(0.1f, h * 0.5f, 0.03f);
            var cam = MakeCamera(new Vector3(0.1f, 0.12f, -0.55f), target, 35f);
            AddOrbit(cam, target);

            var show = new GameObject("Shader Showcase").AddComponent<ShaderShowcase>();
            show.title = "8 OCT · Shader Graph";
            show.animatedRenderers = monkey.GetComponentsInChildren<Renderer>();
            show.spinners = new[] { monkey.transform, reference.transform };
            show.labelAnchors = new[] { MakeAnchor(monkey.transform, h + 0.03f), MakeAnchor(reference.transform, h + 0.03f) };
            show.labels = new[] { "Shader Graph: Hologram", "Original scan" };
            show.notes = new[]
            {
                "Shader Graph material: " + (sgMat != null ? "<color=#7CFC7C>Hologram.shadergraph</color>" : "<color=#FF7C7C>not created yet</color>"),
                "Graph: Assets/RTCG/ShaderGraph/Hologram.shadergraph",
            };
        }

        static Transform MakeAnchor(Transform parent, float height)
        {
            var a = new GameObject("Label anchor").transform;
            a.SetParent(parent, false);
            a.position = parent.position + Vector3.up * height;
            return a;
        }

        // =================================================================== 04 — 15 OCT code shaders
        static void BuildCodeShaders()
        {
            var p = NewProfile("04_CodeShaders");
            NoSky(p);
            FixedExposure(p, 0f);
            Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
            var b = Add<Bloom>(p); b.intensity.Override(0.4f); b.scatter.Override(0.75f);
            var v = Add<Vignette>(p); v.intensity.Override(0.35f);
            MakeVolume(p);

            var dissolve = Custom("Code_Dissolve", "RTCG/Dissolve");
            var fresnel = Custom("Code_Fresnel", "RTCG/Fresnel");
            var combined = Custom("Code_DissolveFresnel", "RTCG/DissolveFresnel");

            var floorMat = Lit("Dark_Floor", new Color(0.03f, 0.035f, 0.045f), 0.85f);
            Prim(PrimitiveType.Cube, "Floor", new Vector3(0, -0.01f, 0.1f), new Vector3(1.4f, 0.02f, 0.8f), floorMat);
            Directional("Floor light", null, new Vector3(50f, -20f, 0f), 2f, 6500f);

            float h = MonkeyHeight();
            var m1 = Monkey("Monkey — Dissolve", new Vector3(-0.3f, 0f, 0f), 200f, 1f, dissolve);
            var m2 = Monkey("Monkey — Fresnel", new Vector3(0f, 0f, 0.05f), 180f, 1f, fresnel);
            var m3 = Monkey("Monkey — Dissolve + Fresnel", new Vector3(0.3f, 0f, 0f), 160f, 1f, combined);

            var target = new Vector3(0f, h * 0.5f, 0.02f);
            var cam = MakeCamera(new Vector3(0f, 0.2f, -0.95f), target, 38f);
            AddOrbit(cam, target);

            var show = new GameObject("Shader Showcase").AddComponent<ShaderShowcase>();
            show.title = "15 OCT · Shader programming (HLSL, no Shader Graph)";
            show.animatedRenderers = m1.GetComponentsInChildren<Renderer>().Concat(m3.GetComponentsInChildren<Renderer>()).ToArray();
            show.spinners = new[] { m1.transform, m2.transform, m3.transform };
            show.labelAnchors = new[] { MakeAnchor(m1.transform, h + 0.03f), MakeAnchor(m2.transform, h + 0.03f), MakeAnchor(m3.transform, h + 0.03f) };
            show.labels = new[] { "1 · Dissolve", "2 · Fresnel rim", "1 + 2 combined" };
            show.notes = new[]
            {
                "Two shaders from ronja-tutorials.com, rewritten for HDRP:",
                "  1. Dissolve — clip() by 3D fBm noise, HDR glow band at the edge",
                "  2. Fresnel — pow(1 − N·V, exponent) rim light",
                "  Combined: bottom-up dissolve, edge glow tinted by the fresnel rim",
                "Files: Assets/RTCG/Shaders/*.shader + RTCGCommon.hlsl",
            };
        }

        // =================================================================== 05 — 29 OCT optimisation
        static void BuildOptimization()
        {
            var p = NewProfile("05_Optimization");
            var ve = Add<VisualEnvironment>(p);
            ve.skyType.Override((int)SkyType.PhysicallyBased);
            ve.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            Add<PhysicallyBasedSky>(p);
            AutoExposure(p);
            Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
            ShadowDistance(p, 60f);
            MakeVolume(p);

            Directional("Sun", null, new Vector3(35f, -40f, 0f), 100000f, 5800f);
            var ground = Lit("Ground_Grass", new Color(0.25f, 0.32f, 0.18f), 0.15f);
            Prim(PrimitiveType.Plane, "Ground", Vector3.zero, new Vector3(20f, 1f, 20f), ground);

            var src = SourceMesh();
            Bounds bb = src.bounds;
            var instMat = MonkeyVariant("Monkey_Instanced", Color.white, 0.35f, 0f, true);
            var tints = new[]
            {
                MonkeyVariant("Monkey_LOD0_Tint", new Color(0.4f, 1f, 0.4f), 0.3f, 0f, true),
                MonkeyVariant("Monkey_LOD1_Tint", new Color(1f, 0.9f, 0.3f), 0.3f, 0f, true),
                MonkeyVariant("Monkey_LOD2_Tint", new Color(1f, 0.35f, 0.3f), 0.3f, 0f, true),
            };

            var cam = MakeCamera(new Vector3(0f, 6f, -16f), Vector3.zero, 50f, 0.1f);
            var orbit = AddOrbit(cam, new Vector3(0f, 0.2f, 0f), 8f);
            orbit.pitch = 18f;
            orbit.maxDistance = 120f;

            var demo = new GameObject("Optimisation Demo").AddComponent<OptimizationDemo>();
            demo.lodMeshes = s_Lods;
            demo.material = instMat;
            demo.lodTintMaterials = tints;
            demo.monkeyScale = 3f;
            demo.monkeyHeight = bb.size.y * 3f;
            demo.meshOffset = new Vector3(-bb.center.x, -bb.min.y, -bb.center.z);
            demo.orbit = orbit;
        }

        // =================================================================== 06 — 5 NOV IBL
        static void BuildIBL()
        {
            var cubes = AssetDatabase.FindAssets("t:Cubemap", new[] { HdriDir })
                .Select(g => AssetDatabase.LoadAssetAtPath<Cubemap>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c != null).OrderByDescending(c => c.name.Contains("Studio")).ToArray();

            var p = NewProfile("06_IBL");
            var ve = Add<VisualEnvironment>(p);
            ve.skyType.Override((int)SkyType.HDRI);
            ve.skyAmbientMode.Override(SkyAmbientMode.Dynamic);
            var sky = Add<HDRISky>(p);
            if (cubes.Length > 0) sky.hdriSky.Override(cubes[0]);
            sky.rotation.Override(0f);
            sky.updateMode.Override(EnvironmentUpdateMode.Realtime);
            Add<Fog>(p).enabled.Override(false);
            AutoExposure(p);
            Grade(p, 0.15f, 0.2f);
            var vol = MakeVolume(p);

            var chrome = Lit("IBL_Chrome", new Color(0.95f, 0.95f, 0.95f), 0.97f, 1f);
            var roughMetal = Lit("IBL_RoughMetal", new Color(0.9f, 0.75f, 0.5f), 0.45f, 1f);
            var diffuse = Lit("IBL_Diffuse", new Color(0.8f, 0.8f, 0.8f), 0.05f);
            var platform = Lit("IBL_Platform", new Color(0.12f, 0.12f, 0.13f), 0.6f);

            Prim(PrimitiveType.Cylinder, "Platform", new Vector3(0, -0.01f, 0), new Vector3(0.9f, 0.01f, 0.9f), platform);
            Prim(PrimitiveType.Sphere, "Chrome sphere", new Vector3(-0.25f, 0.06f, 0.12f), Vector3.one * 0.12f, chrome);
            Prim(PrimitiveType.Sphere, "Rough metal sphere", new Vector3(0.25f, 0.06f, 0.12f), Vector3.one * 0.12f, roughMetal);
            Prim(PrimitiveType.Sphere, "Diffuse sphere", new Vector3(0f, 0.06f, 0.3f), Vector3.one * 0.12f, diffuse);
            var monkey = Monkey("Monkey", Vector3.zero, 190f, 1.4f);

            float h = MonkeyHeight() * 1.4f;
            var target = new Vector3(0f, h * 0.45f, 0.08f);
            var cam = MakeCamera(new Vector3(0.15f, 0.2f, -0.7f), target, 40f);
            AddOrbit(cam, target, 6f);

            var demo = new GameObject("IBL Demo").AddComponent<IBLDemo>();
            demo.volume = vol;
            demo.hdris = cubes;
            demo.hdriNames = cubes.Select(c => c.name.Replace("RTCG_", "") + " (own render)").ToArray();
            demo.cameraData = cam.GetComponent<HDAdditionalCameraData>();
            demo.monkeyRenderers = monkey.GetComponentsInChildren<Renderer>();
            demo.monkeyMaterials = new[]
            {
                MonkeyMat(),
                MonkeyVariant("Monkey_Chrome", new Color(0.95f, 0.95f, 0.95f), 0.95f, 1f, false),
                MonkeyVariant("Monkey_GlossyWhite", new Color(0.9f, 0.9f, 0.9f), 0.85f, 0f, false),
            };
            demo.materialNames = new[] { "Scan texture (wood)", "Chrome (pure reflection)", "Glossy white (diffuse + specular)" };
        }

        // =================================================================== 07 — 12 NOV mesh analysis
        static void BuildMeshAnalysis()
        {
            var p = NewProfile("07_MeshAnalysis");
            NoSky(p);
            FixedExposure(p, 0f);
            Add<Tonemapping>(p).mode.Override(TonemappingMode.ACES);
            var b = Add<Bloom>(p); b.intensity.Override(0.25f);
            MakeVolume(p);

            Directional("Key", null, new Vector3(40f, -30f, 0f), 3.5f, 6500f);
            var floorMat = Lit("Dark_Floor", new Color(0.03f, 0.035f, 0.045f), 0.85f);
            Prim(PrimitiveType.Cube, "Floor", new Vector3(0, -0.01f, 0.05f), new Vector3(1.4f, 0.02f, 0.6f), floorMat);

            var vcShader = Shader.Find("RTCG/VertexColor");
            var vc = LoadOrCreate("Analysis_VertexColorLit", vcShader);
            vc.SetFloat("_Emission", 1f);
            var line = LoadOrCreate("Analysis_Lines", vcShader);
            line.SetFloat("_Emission", 2.5f);
            var xray = LoadOrCreate("Analysis_Lines_XRay", vcShader);
            xray.SetFloat("_Emission", 4f);
            xray.SetFloat("_ZTest", (float)CompareFunction.Always);
            xray.renderQueue = 3100;
            EditorUtility.SetDirty(vc); EditorUtility.SetDirty(line); EditorUtility.SetDirty(xray);

            var root = new GameObject("Mesh Analysis").AddComponent<MeshAnalysis>();
            Transform A = new GameObject("A · Octree").transform; A.position = new Vector3(-0.32f, 0f, 0f); A.rotation = Quaternion.Euler(0, 200f, 0);
            Transform B = new GameObject("B · PCA").transform; B.position = new Vector3(0f, 0f, 0.05f); B.rotation = Quaternion.Euler(0, 180f, 0);
            Transform C = new GameObject("C · Voxels").transform; C.position = new Vector3(0.32f, 0f, 0f); C.rotation = Quaternion.Euler(0, 160f, 0);
            root.sourceMesh = SourceMesh();
            root.colorTexture = s_ColorCopy;
            root.vertexColorMaterial = vc;
            root.lineMaterial = line;
            root.xrayLineMaterial = xray;
            root.texturedMaterial = MonkeyMat();
            root.octreeRoot = A; root.pcaRoot = B; root.voxelRoot = C;

            float h = MonkeyHeight();
            var target = new Vector3(0f, h * 0.5f, 0.02f);
            var cam = MakeCamera(new Vector3(0f, 0.2f, -0.95f), target, 38f);
            AddOrbit(cam, target);
        }
    }
}
#endif
