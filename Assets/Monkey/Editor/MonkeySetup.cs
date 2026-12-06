// Sets up the scanned monkey: texture import settings, a Lit material for the
// active render pipeline (HDRP or URP), a prefab with its pivot at the base,
// and a new scene (Assets/Scenes/MonkeyScene.unity) with the monkey in it.
// Runs once automatically; re-run via Tools > Monkey.
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class MonkeySetup
{
    const string Folder     = "Assets/Monkey";
    const string ModelPath  = Folder + "/Monkey.obj";
    const string DiffPath   = Folder + "/tex_u1_v1_diffuse.jpg";
    const string NormPath   = Folder + "/tex_u1_v1_normal.jpg";
    const string MatPath    = Folder + "/Monkey_Mat.mat";
    const string PrefabPath = Folder + "/Monkey.prefab";
    const string ScenePath  = "Assets/Scenes/MonkeyScene.unity";

    static MonkeySetup()
    {
        EditorApplication.delayCall += () =>
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath) == null) return;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null) BuildPrefab();
            // The test scene is no longer made automatically: use Tools > Monkey > Create Monkey Scene.
        };
    }

    static bool IsHDRP
    {
        get
        {
            var rp = GraphicsSettings.currentRenderPipeline;
            return rp != null && rp.GetType().Name.Contains("HDRenderPipeline");
        }
    }

    [MenuItem("Tools/Monkey/Rebuild Prefab")]
    public static void BuildPrefab()
    {
        SetupTexture(DiffPath, false);
        SetupTexture(NormPath, true);
        var diff = AssetDatabase.LoadAssetAtPath<Texture2D>(DiffPath);
        var norm = AssetDatabase.LoadAssetAtPath<Texture2D>(NormPath);

        Shader shader = IsHDRP ? Shader.Find("HDRP/Lit")
                               : (Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));

        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, MatPath); }
        mat.shader = shader;

        if (IsHDRP)
        {
            mat.SetTexture("_BaseColorMap", diff);
            mat.SetTexture("_NormalMap", norm);
            mat.SetFloat("_Smoothness", 0.2f);
            mat.EnableKeyword("_NORMALMAP");
            mat.EnableKeyword("_NORMALMAP_TANGENT_SPACE");
            // HDRP needs its keywords/passes refreshed after editing from code
            var t = System.Type.GetType("UnityEngine.Rendering.HighDefinition.HDMaterial, Unity.RenderPipelines.HighDefinition.Runtime");
            t?.GetMethod("ValidateMaterial")?.Invoke(null, new object[] { mat });
        }
        else
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", diff);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", diff);
            if (mat.HasProperty("_BumpMap")) { mat.SetTexture("_BumpMap", norm); mat.EnableKeyword("_NORMALMAP"); }
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.2f);
        }
        EditorUtility.SetDirty(mat);

        var mi = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (mi != null)
        {
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (o is Material m)
                    mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), m.name), mat);
            mi.SaveAndReimport();
        }

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        var root = new GameObject("Monkey");
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.transform.SetParent(root.transform, false);
        var rs = inst.GetComponentsInChildren<Renderer>();
        foreach (var r in rs) r.sharedMaterial = mat;
        if (rs.Length > 0)
        {
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            var box = root.AddComponent<BoxCollider>();
            box.center = new Vector3(0f, b.extents.y, 0f);
            box.size = b.size;
        }

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        Debug.Log("[MonkeySetup] Prefab ready: " + PrefabPath);
    }

    [MenuItem("Tools/Monkey/Create Monkey Scene")]
    public static void BuildScene()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null) { BuildPrefab(); prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // Default objects = camera + directional light (set up by the active pipeline)
        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ground.name = "Ground";
        ground.transform.localScale = Vector3.one * 0.5f;

        var monkey = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        monkey.transform.position = Vector3.zero;

        // The scan is real size (~14 cm), so frame the camera close
        var cam = Camera.main;
        if (cam != null)
        {
            cam.transform.position = new Vector3(0.25f, 0.2f, -0.35f);
            cam.transform.LookAt(new Vector3(0f, 0.07f, 0f));
            cam.nearClipPlane = 0.01f;
        }

        if (!AssetDatabase.IsValidFolder("Assets/Scenes")) AssetDatabase.CreateFolder("Assets", "Scenes");
        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = monkey;
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log("[MonkeySetup] Scene ready: " + ScenePath);
    }

    static void SetupTexture(string path, bool normal)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null) return;
        ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = !normal;
        ti.maxTextureSize = 4096;
        ti.SaveAndReimport();
    }
}
#endif
