using RTCG;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// 05 Nov, second IBL scene: the kloofendal HDRI as HDRP's sky, lighting three monkeys
/// (textured wood, chrome, rough metal) with a reflection probe around them.
/// </summary>
internal static class HdriIblBuilder
{
    private const string ScenePath = "Assets/RTCG/Scenes/06b_IBL_HDRI_05Nov.unity";
    private const string Hdri = "Assets/RTCG/HDRI/kloofendal_48d_partly_cloudy_puresky_2k.hdr";

    [MenuItem("Tools/RTCG/Build 05 Nov HDRI Lighting (HDRP)")]
    private static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // HDRP's HDRI sky needs a cubemap: import the lat-long .hdr as one.
        var importer = (TextureImporter)AssetImporter.GetAtPath(Hdri);
        if (importer.textureShape != TextureImporterShape.TextureCube)
        {
            importer.textureShape = TextureImporterShape.TextureCube;
            importer.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
            importer.SaveAndReimport();
        }
        var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(Hdri);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        const string profilePath = "Assets/RTCG/Materials/IBL_HDRI_Sky_HDRP.asset";
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);
        var environment = profile.Add<VisualEnvironment>();
        environment.skyType.Override((int)SkyType.HDRI);
        environment.skyAmbientMode.Override(SkyAmbientMode.Dynamic);   // diffuse light from the HDRI, no baking needed
        profile.Add<HDRISky>().hdriSky.Override(cubemap);   // background, diffuse light and reflections
        profile.Add<Fog>().enabled.Override(false);
        var exposure = profile.Add<Exposure>();
        exposure.mode.Override(ExposureMode.Automatic);
        exposure.compensation.Override(1.5f);   // the bright sky would otherwise leave the wooden monkey dark
        profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        var volume = new GameObject("HDRI sky").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Monkey/Monkey.obj");
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath("Assets/Monkey/Monkey.obj"))
            if (asset is Mesh m) { mesh = m; break; }
        Monkey("Monkey (textured)", -.8f, mesh, AssetDatabase.LoadAssetAtPath<Material>("Assets/Monkey/Monkey_Mat.mat"));
        Monkey("Monkey (chrome)", 0, mesh, Metal("IBL_Chrome_HDRP", Color.white, 1));
        Monkey("Monkey (rough metal)", .8f, mesh, Metal("IBL_RoughMetal_HDRP", new Color(0, .94f, 1), .45f));

        var probeObject = new GameObject("Reflection Probe");
        // In front of the monkeys: at (0, .45, 0) the probe would sit inside the chrome monkey and capture only its inside.
        probeObject.transform.position = new Vector3(0, .45f, -.7f);
        probeObject.AddComponent<ReflectionProbe>();
        var probe = probeObject.GetComponent<HDAdditionalReflectionData>() ?? probeObject.AddComponent<HDAdditionalReflectionData>();
        probe.mode = ProbeSettings.Mode.Realtime;
        probe.realtimeMode = ProbeSettings.RealtimeMode.EveryFrame;   // follows the orbiting camera and the moving reflections
        probe.influenceVolume.shape = InfluenceShape.Box;
        probe.influenceVolume.boxSize = new Vector3(3.2f, 1.5f, 2.6f);   // reaches back past the monkeys

        var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        camera.gameObject.AddComponent<HDAdditionalCameraData>().antialiasing =
            HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
        camera.transform.SetPositionAndRotation(new Vector3(0, .55f, -2.3f), Quaternion.Euler(6, 0, 0));
        camera.gameObject.AddComponent<AudioListener>();
        var orbit = camera.gameObject.AddComponent<OrbitCamera>();
        orbit.target = new Vector3(0, .3f, 0);
        orbit.distance = 2.3f;
        orbit.autoRotateSpeed = 6;   // slow turn so the reflections move

        // A glossy floor to stand on, so the monkeys and the sky reflect in it.
        var floor = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        floor.name = "Floor";
        floor.transform.localScale = new Vector3(3.4f, .01f, 3.4f);
        floor.transform.position = new Vector3(0, -.01f, 0);
        Object.DestroyImmediate(floor.GetComponent<Collider>());
        floor.GetComponent<MeshRenderer>().sharedMaterial = Metal("IBL_Floor_HDRP", new Color(.35f, .35f, .37f), .8f, 0);

        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
    }

    private static void Monkey(string name, float x, Mesh mesh, Material material)
    {
        var root = new GameObject(name);
        root.transform.SetPositionAndRotation(new Vector3(x, 0, 0), Quaternion.Euler(0, 180, 0));
        root.transform.localScale = Vector3.one * 6;
        var holder = new GameObject("Mesh");
        holder.transform.SetParent(root.transform, false);
        holder.transform.localPosition = new Vector3(.108821355f, -.37431496f, .051824197f);
        holder.AddComponent<MeshFilter>().sharedMesh = mesh;
        holder.AddComponent<MeshRenderer>().sharedMaterial = material;
    }

    private static Material Metal(string name, Color colour, float smoothness, float metallic = 1)
    {
        string path = "Assets/RTCG/Materials/" + name + ".mat";
        AssetDatabase.DeleteAsset(path);
        var material = new Material(Shader.Find("HDRP/Lit")) { name = name };
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        HDMaterial.ValidateMaterial(material);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
