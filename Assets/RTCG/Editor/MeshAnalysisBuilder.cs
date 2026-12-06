using System;
using System.Linq;
using RTCG;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Builds the 12 NOV scene: the analysis results from Analysis3D/monkey_analysis.py, shown live
/// on the scanned monkey (see MeshAnalysisViewer for the controls). Re-run the Python "export"
/// step first if the analysis changes.
/// </summary>
internal static class MeshAnalysisBuilder
{
    private const string ScenePath = "Assets/RTCG/Scenes/07_MeshAnalysis_12Nov.unity";
    private const string DataDir = "Assets/RTCG/Generated/MeshAnalysis/";
    private const string Materials = "Assets/RTCG/Materials/";
    private static readonly Color Background = new Color(.16f, .175f, .21f);   // the pictorial images' slate grey

    [MenuItem("Tools/RTCG/Build Mesh Analysis Scene (12 Nov)")]
    private static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var shader = Shader.Find("RTCG/MeshAnalysisView");
        if (shader == null) throw new InvalidOperationException("Shader RTCG/MeshAnalysisView did not compile.");
        var data = Required<TextAsset>(DataDir + "monkey_analysis.bytes");
        var info = Required<TextAsset>(DataDir + "monkey_analysis.json");
        var albedo = Required<Texture2D>("Assets/Monkey/tex_u1_v1_diffuse.jpg");

        var surface = Mat("Analysis_Surface", shader);
        surface.SetTexture("_BaseMap", albedo);
        surface.SetFloat("_Unlit", 0);
        var lines = Mat("Analysis_CubeLines", shader);
        lines.SetFloat("_Unlit", 1);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, .97f, .92f);
        sun.intensity = 1.1f;
        sun.shadows = LightShadows.None;
        sun.transform.rotation = Quaternion.Euler(35, 150, 0);   // from the upper right, in front of the face
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.3f, .31f, .35f);
        RenderSettings.skybox = null;

        var viewerObject = new GameObject("Mesh Analysis");
        var viewer = viewerObject.AddComponent<MeshAnalysisViewer>();
        viewer.data = data;
        viewer.info = info;
        viewer.material = surface;
        viewer.lineMaterial = lines;

        var camera = new GameObject("Main Camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Background;
        camera.fieldOfView = 30;
        camera.nearClipPlane = .01f;
        camera.farClipPlane = 20;
        var cameraData = camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = false;   // the colour maps must stay exactly as computed
        cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camera.gameObject.AddComponent<AudioListener>();
        var orbit = camera.gameObject.AddComponent<OrbitCamera>();
        orbit.target = new Vector3(0, .077f, 0);   // half of the 154 mm tall monkey
        orbit.distance = .42f;
        orbit.yaw = 180;   // the scan faces +Z
        orbit.pitch = 12;
        orbit.minDistance = .12f;
        orbit.maxDistance = 3;
        orbit.SnapToTarget();
        camera.transform.SetPositionAndRotation(
            orbit.target + Quaternion.Euler(orbit.pitch, orbit.yaw, 0) * new Vector3(0, 0, -orbit.distance),
            Quaternion.Euler(orbit.pitch, orbit.yaw, 0));
        viewer.orbit = orbit;

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings();
        AssetDatabase.SaveAssets();
    }

    private static Material Mat(string name, Shader shader)
    {
        string path = Materials + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static T Required<T>(string path) where T : UnityEngine.Object =>
        AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException("Missing " + path +
            (path.StartsWith(DataDir) ? " - run: python Analysis3D/monkey_analysis.py export" : ""));

    private static void AddToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == ScenePath)) return;
        int after = scenes.FindIndex(s => s.path.Contains("06_IBL"));
        scenes.Insert(after >= 0 ? after + 1 : scenes.Count, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
