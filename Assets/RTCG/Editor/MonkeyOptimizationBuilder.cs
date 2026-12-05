using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace RTCG.EditorTools
{
    // Builds the URP scene for the 29 Oct optimisation exercise.
    public static class MonkeyOptimizationBuilder
    {
        public const string ScenePath = "Assets/RTCG/Scenes/05b_Optimization_URP_29Oct.unity";
        const string GroundMatPath = "Assets/RTCG/Materials/Opt_Ground_URP.mat";

        [MenuItem("Tools/RTCG/Build 29 Oct Optimization (URP)")]
        public static void BuildMenu() => Build();

        public static string Build()
        {
            var lod0 = AssetDatabase.LoadAllAssetsAtPath("Assets/Monkey/Monkey.obj").OfType<Mesh>().First();
            var lod1 = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/RTCG/Generated/Monkey_LOD1.asset");
            var lod2 = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/RTCG/Generated/Monkey_LOD2.asset");
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/MonkeySubmission/Monkey_Mat URP.mat");
            var diffuse = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Monkey/tex_u1_v1_diffuse.jpg");
            var normal = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Monkey/tex_u1_v1_normal.jpg");
            if (lod0 == null || lod1 == null || lod2 == null || mat == null || diffuse == null || normal == null)
                throw new System.Exception("Missing monkey asset (mesh, LOD mesh, URP material or texture).");

            var ground = AssetDatabase.LoadAssetAtPath<Material>(GroundMatPath);
            if (ground == null)
            {
                ground = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                ground.SetColor("_BaseColor", new Color(0.36f, 0.38f, 0.36f));
                ground.SetFloat("_Smoothness", 0.15f);
                AssetDatabase.CreateAsset(ground, GroundMatPath);
            }

            // if the open scene has unsaved changes, build next to it so they are not lost
            var previous = SceneManager.GetActiveScene();
            bool keepPrevious = previous.isDirty && previous.path != ScenePath;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, keepPrevious ? NewSceneMode.Additive : NewSceneMode.Single);
            SceneManager.SetActiveScene(scene);

            // lighting
            var sunGo = new GameObject("Sun");
            sunGo.transform.rotation = Quaternion.Euler(42f, -35f, 0f);
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.6f;
            sun.color = new Color(1f, 0.95f, 0.88f);
            sun.shadows = LightShadows.Soft;
            RenderSettings.sun = sun;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(.52f, .6f, .72f);
            RenderSettings.ambientEquatorColor = new Color(.3f, .32f, .34f);
            RenderSettings.ambientGroundColor = new Color(.14f, .13f, .12f);
            RenderSettings.fog = false;
            Lightmapping.lightingSettings = new LightingSettings { bakedGI = false, realtimeGI = false };

            // Camera
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.12f, 0.14f, 0.17f);
            cam.fieldOfView = 50f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 300f;
            camGo.AddComponent<AudioListener>();
            var orbit = camGo.AddComponent<OrbitCamera>();
            orbit.maxDistance = 150f;
            orbit.target = new Vector3(0f, 0.6f, 0f); orbit.distance = 4.6f; orbit.pitch = 6f; orbit.yaw = 0f;
            camGo.transform.SetPositionAndRotation(new Vector3(0f, 1.1f, -3.5f), Quaternion.Euler(10f, 0f, 0f));

            // Ground
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.name = "Ground";
            plane.transform.position = new Vector3(0f, 0f, 18f);
            plane.transform.localScale = new Vector3(10f, 1f, 10f);
            plane.GetComponent<MeshRenderer>().sharedMaterial = ground;
            Object.DestroyImmediate(plane.GetComponent<Collider>());

            // Controller
            var labGo = new GameObject("Optimization");
            var lab = labGo.AddComponent<MonkeyOptimizationLab>();
            lab.lodMeshes = new[] { lod0, lod1, lod2 };
            lab.baseMaterial = mat;
            lab.diffuse = diffuse;
            lab.normal = normal;

            EditorSceneManager.SaveScene(scene, ScenePath);
            if (keepPrevious)
            {
                SceneManager.SetActiveScene(previous);
                EditorSceneManager.CloseScene(scene, true);
                return "Saved " + ScenePath + " (kept your open scene; open the new one from the Project window)";
            }
            return "Saved and opened " + ScenePath;
        }
    }
}
