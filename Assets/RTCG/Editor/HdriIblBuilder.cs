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
        profile.Add<VisualEnvironment>().skyType.Override((int)SkyType.HDRI);
        profile.Add<HDRISky>().hdriSky.Override(cubemap);   // background, diffuse light and reflections
        profile.Add<Fog>().enabled.Override(false);
        profile.Add<Exposure>().mode.Override(ExposureMode.Automatic);
        profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        var volume = new GameObject("HDRI sky").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;

        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Monkey/Monkey.obj");
        foreach (var asset in AssetDatabase.LoadAllAssetsAtPath("Assets/Monkey/Monkey.obj"))
            if (asset is Mesh m) { mesh = m; break; }
        Monkey("Monkey (textured)", -1.2f, mesh, AssetDatabase.LoadAssetAtPath<Material>("Assets/Monkey/Monkey_Mat.mat"));
        Monkey("Monkey (chrome)", 0, mesh, Metal("IBL_Chrome_HDRP", Color.white, 1));
        Monkey("Monkey (rough metal)", 1.2f, mesh, Metal("IBL_RoughMetal_HDRP", new Color(0, .94f, 1), .45f));

        var probeObject = new GameObject("Reflection Probe");
        probeObject.transform.position = new Vector3(0, .45f, 0);
        probeObject.AddComponent<ReflectionProbe>();
        var probe = probeObject.GetComponent<HDAdditionalReflectionData>() ?? probeObject.AddComponent<HDAdditionalReflectionData>();
        probe.mode = ProbeSettings.Mode.Realtime;
        probe.realtimeMode = ProbeSettings.RealtimeMode.OnEnable;
        probe.influenceVolume.shape = InfluenceShape.Box;
        probe.influenceVolume.boxSize = new Vector3(4, 2, 2);

        var camera = new GameObject("Main Camera") { tag = "MainCamera" }.AddComponent<Camera>();
        camera.gameObject.AddComponent<HDAdditionalCameraData>().antialiasing =
            HDAdditionalCameraData.AntialiasingMode.TemporalAntialiasing;
        camera.transform.SetPositionAndRotation(new Vector3(0, .85f, -4.6f), Quaternion.Euler(5, 0, 0));
        camera.gameObject.AddComponent<AudioListener>();
        var orbit = camera.gameObject.AddComponent<OrbitCamera>();
        orbit.target = new Vector3(0, .45f, 0);
        orbit.distance = 4.6f;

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

    private static Material Metal(string name, Color colour, float smoothness)
    {
        string path = "Assets/RTCG/Materials/" + name + ".mat";
        AssetDatabase.DeleteAsset(path);
        var material = new Material(Shader.Find("HDRP/Lit")) { name = name };
        material.SetColor("_BaseColor", colour);
        material.SetFloat("_Metallic", 1);
        material.SetFloat("_Smoothness", smoothness);
        HDMaterial.ValidateMaterial(material);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
