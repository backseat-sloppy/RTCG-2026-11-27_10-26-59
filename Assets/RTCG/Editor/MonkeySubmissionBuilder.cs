using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

internal static class MonkeySubmissionBuilder
{
    private const string Folder = "Assets/MonkeySubmission";
    private const string ScenePath = Folder + "/MonkeyOutdoor_URP.unity";
    private const string Sample = "Assets/TerrainDemoScene_HDRP/";
    private static string SettingsKey => Application.dataPath + "/MonkeyPreviousRenderPipelines";

    [MenuItem("Tools/Monkey Submission/Refine Outdoor Composition")]
    private static void Refine()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath || GameObject.Find("Trail edge accents") != null) return;
        var terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
        var set = GameObject.Find("Sample rocks and grasses").transform;
        foreach (Transform prop in set)
        {
            if (prop.name.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) < 0) continue;
            var size = BoundsOf(prop.gameObject).size;
            if (size.y < .65f) continue;
            prop.position -= Vector3.up * Mathf.Min(size.y * .29f, 1.35f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(prop);
        }
        foreach (var suffix in new[] { "A", "C" })
        {
            var name = "Rock_Overgrown_" + suffix;
            var mat = Required<Material>(Folder + "/" + name + " URP.mat");
            string textures = Sample + "Prefabs/Rocks/Textures/" + name + "/" + name;
            mat.SetTexture("_BaseMap", Required<Texture2D>(textures + "_BaseColor.tif"));
            mat.SetTexture("_BumpMap", Required<Texture2D>(textures + "_Normal.tif"));
            mat.EnableKeyword("_NORMALMAP");
            mat.SetColor("_BaseColor", new Color(.57f, .63f, .51f));
            mat.SetFloat("_Smoothness", .16f);
            EditorUtility.SetDirty(mat);
        }
        var accents = new GameObject("Trail edge accents").transform;
        var grass = Required<GameObject>(Sample + "Prefabs/Details/Grass_A.prefab");
        var grassMaterial = Required<Material>(Folder + "/Grass URP.mat");
        foreach (var spot in new[]
        {
            new Vector3(-1.35f, .52f, -.8f), new Vector3(-1.65f, .40f, -.76f),
            new Vector3(1.25f, .44f, -.38f), new Vector3(1.46f, .50f, -.1f),
            new Vector3(1.43f, .46f, .64f), new Vector3(-1.15f, .50f, 1.12f),
            new Vector3(-.64f, .40f, 1.72f), new Vector3(1.03f, .55f, 2f),
        })
        {
            var clump = Place(grass, accents, terrain, spot.x, spot.z, spot.y, 60 + spot.x * 65, false);
            foreach (var renderer in clump.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                Array.Fill(materials, grassMaterial);
                renderer.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }
        var sun = GameObject.Find("Warm afternoon sun").GetComponent<Light>();
        sun.intensity = 1.85f;
        sun.shadowStrength = .72f;
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    [MenuItem("Tools/Monkey Submission/Build or Open URP Scene")]
    private static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "MonkeySubmission");
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            EditorSceneManager.OpenScene(ScenePath);
            EnableUrp();
            return;
        }

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var terrain = BuildTerrain();
        var set = new GameObject("Sample rocks and grasses").transform;
        var conversions = new Dictionary<Material, Material>();
        GameObject Rock(string asset, float x, float z, float width, float yaw)
        {
            var prefab = Required<GameObject>(Sample + "Prefabs/Rocks/" + asset + ".prefab");
            var obj = Place(prefab, set, terrain, x, z, width, yaw, true);
            ConvertMaterials(obj, conversions);
            return obj;
        }

        Rock("Rock_Overgrown_A", -1.85f, 1.65f, 3.4f, -18);
        var focusRock = Rock("Rock_C_01", 1.9f, 3.3f, 2.65f, 30);
        Rock("Rock_B_02", .8f, 5.5f, 2.55f, 68);
        Rock("Rock_Overgrown_C", -3.7f, 5.3f, 4.2f, 130);
        Rock("Rock_A_01", 5.1f, 9.5f, 5.4f, 13);
        Rock("Rock_D", -5.8f, 11f, 6f, 238);
        Rock("Rock_B_01", -1.5f, -1.3f, .45f, 58);
        Rock("Rock_A_02", 1.20f, .38f, .35f, 121);
        Rock("Rock_C_02", 1.43f, -1.7f, .62f, 12);
        Rock("Rock_A_01", 3.55f, -.35f, 1.5f, 105);

        var grass = Required<GameObject>(Sample + "Prefabs/Details/Grass_A.prefab");
        var grassMaterial = Lit("Grass URP",
            Required<Texture2D>(Sample + "Prefabs/Details/Textures/Grass_A_BaseColor.tif"),
            Required<Texture2D>(Sample + "Prefabs/Details/Textures/Grass_A_Normal.tif"), .22f);
        grassMaterial.SetFloat("_AlphaClip", 1);
        grassMaterial.SetFloat("_Cutoff", .45f);
        grassMaterial.SetFloat("_Cull", 0);
        grassMaterial.EnableKeyword("_ALPHATEST_ON");
        grassMaterial.SetOverrideTag("RenderType", "TransparentCutout");
        grassMaterial.renderQueue = (int)RenderQueue.AlphaTest;
        var rng = new System.Random(153);
        for (int i = 0; i < 56; i++)
        {
            float x = (float)rng.NextDouble() * 11 - 5.5f;
            float z = (float)rng.NextDouble() * 13 - 3.2f;
            if (Mathf.Abs(x) < 1.15f && z < 2.3f) continue;
            var clump = Place(grass, set, terrain, x, z, .22f + (float)rng.NextDouble() * .32f,
                rng.Next(360), false);
            foreach (var renderer in clump.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                Array.Fill(materials, grassMaterial);
                renderer.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        var subject = Place(Required<GameObject>("Assets/Monkey/Monkey.prefab"), null, terrain,
            0, 0, 1.03f, 150, false);
        subject.name = "Monkey — textured photogrammetry scan";
        ConvertMaterials(subject, conversions);

        var sun = LightAt("Warm afternoon sun", LightType.Directional, Vector3.zero,
            new Vector3(.73f, -.53f, .44f), 2.25f, 4800);
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = .85f;
        sun.shadowBias = .04f;
        sun.shadowNormalBias = .18f;
        RenderSettings.sun = sun;
        var fillPos = new Vector3(2.2f, 2.5f, -2.1f);
        LightAt("Cool sky bounce", LightType.Spot, fillPos,
            BoundsOf(subject).center - fillPos, 1.6f, 7900);
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(.51f, .62f, .76f);
        RenderSettings.ambientEquatorColor = new Color(.25f, .29f, .33f);
        RenderSettings.ambientGroundColor = new Color(.13f, .12f, .09f);
        RenderSettings.ambientIntensity = .9f;
        var sky = new Material(Shader.Find("Skybox/Procedural"));
        sky.SetFloat("_SunSize", .026f);
        sky.SetFloat("_AtmosphereThickness", .92f);
        sky.SetColor("_GroundColor", new Color(.34f, .34f, .29f));
        AssetDatabase.CreateAsset(sky, Folder + "/Daylight sky.mat");
        RenderSettings.skybox = sky;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = new Color(.61f, .70f, .76f);
        RenderSettings.fogStartDistance = 19;
        RenderSettings.fogEndDistance = 43;

        var camera = new GameObject("Main Camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.clearFlags = CameraClearFlags.Skybox;
        camera.allowHDR = true;
        camera.nearClipPlane = .04f;
        camera.farClipPlane = 140;
        camera.usePhysicalProperties = true;
        camera.focalLength = 46;
        camera.aperture = 2.8f;
        camera.transform.position = new Vector3(-.58f, Ground(terrain, 0, 0) + .82f, -3.75f);
        var subjectCenter = BoundsOf(subject).center;
        camera.transform.LookAt(subjectCenter + new Vector3(.13f, .015f, 0));
        var cameraData = camera.GetUniversalAdditionalCameraData();
        cameraData.renderPostProcessing = true;
        cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cameraData.antialiasingQuality = AntialiasingQuality.High;
        cameraData.stopNaN = true;
        cameraData.dithering = true;
        camera.gameObject.AddComponent<AudioListener>();

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, Folder + "/Outdoor camera effects.asset");
        var volume = new GameObject("Global volume — camera effects").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = profile;
        var focus = profile.Add<DepthOfField>();
        focus.mode.Override(DepthOfFieldMode.Bokeh);
        focus.focusDistance.Override(Vector3.Dot(subjectCenter - camera.transform.position, camera.transform.forward));
        focus.focalLength.Override(65);
        focus.aperture.Override(2.4f);
        focus.highQualitySampling.Override(true);
        var bloom = profile.Add<Bloom>();
        bloom.threshold.Override(1.05f);
        bloom.intensity.Override(.24f);
        bloom.highQualityFiltering.Override(true);
        profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        profile.Add<ColorAdjustments>().postExposure.Override(0);
        profile.Add<Vignette>().intensity.Override(.11f);
        foreach (var effect in profile.components)
            AssetDatabase.AddObjectToAsset(effect, profile);

        var lab = camera.gameObject.AddComponent<MonkeyCameraLab>();
        lab.volume = volume;
        lab.sunlight = sun;
        lab.subjectFocus = focus.focusDistance.value;
        lab.backgroundFocus = Vector3.Dot(BoundsOf(focusRock).center - camera.transform.position, camera.transform.forward);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        EnableUrp();
        Selection.activeGameObject = subject;
    }

    private static Terrain BuildTerrain()
    {
        var data = new TerrainData { heightmapResolution = 257, alphamapResolution = 256,
            size = new Vector3(76, 12, 76) };
        data.terrainLayers = Array.ConvertAll(new[] { "Grass_Soil_A", "Pebbles_B", "Grass_Moss_A" },
            layer => Required<TerrainLayer>(Sample + "Terrain/Layers/" + layer + ".terrainlayer"));
        var height = new float[257, 257];
        for (int z = 0; z < 257; z++)
        for (int x = 0; x < 257; x++)
        {
            float wx = x / 256f * 76 - 38;
            float wz = z / 256f * 76 - 17;
            float rolling = Mathf.PerlinNoise(wx * .09f + 80, wz * .092f + 32) * 2.35f;
            float roughness = Mathf.PerlinNoise(wx * .39f + 16, wz * .41f + 41) * .36f;
            float distance = Mathf.Sqrt(wx * wx + Mathf.Max(0, wz) * Mathf.Max(0, wz));
            float foothill = Mathf.InverseLerp(1.2f, 8f, distance);
            height[z, x] = (1.15f + (rolling + roughness) * foothill) / 12;
        }
        data.SetHeights(0, 0, height);
        var layers = new float[256, 256, 3];
        for (int z = 0; z < 256; z++)
        for (int x = 0; x < 256; x++)
        {
            float wx = x / 255f * 76 - 38;
            float wz = z / 255f * 76 - 17;
            float edge = Mathf.Abs(wx - .23f * Mathf.Sin(wz * .56f));
            float noise = Mathf.PerlinNoise(x * .26f + 12, z * .27f + 11);
            float gravel = Mathf.Clamp01(1.15f - edge * .62f + (noise - .5f) * .8f);
            float moss = (1 - gravel) * noise * .75f;
            layers[z, x, 0] = 1 - gravel - moss;
            layers[z, x, 1] = gravel;
            layers[z, x, 2] = moss;
        }
        data.SetAlphamaps(0, 0, layers);
        AssetDatabase.CreateAsset(data, Folder + "/Rocky trail terrain.asset");
        var obj = Terrain.CreateTerrainGameObject(data);
        obj.name = "Rocky trail terrain";
        obj.transform.position = new Vector3(-38, -1.15f, -17);
        var terrain = obj.GetComponent<Terrain>();
        var material = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
        AssetDatabase.CreateAsset(material, Folder + "/Terrain URP.mat");
        terrain.materialTemplate = material;
        terrain.drawInstanced = true;
        terrain.heightmapPixelError = 2;
        terrain.basemapDistance = 50;
        return terrain;
    }

    private static float Ground(Terrain terrain, float x, float z) =>
        terrain.SampleHeight(new Vector3(x, 0, z)) + terrain.transform.position.y;

    private static GameObject Place(GameObject prefab, Transform parent, Terrain terrain,
        float x, float z, float dimension, float yaw, bool width)
    {
        var obj = (GameObject)PrefabUtility.InstantiatePrefab(prefab, SceneManager.GetActiveScene());
        obj.transform.SetParent(parent);
        obj.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var bounds = BoundsOf(obj);
        obj.transform.localScale *= dimension / Mathf.Max(.001f, width ? bounds.size.x : bounds.size.y);
        bounds = BoundsOf(obj);
        obj.transform.position += new Vector3(x - bounds.center.x,
            Ground(terrain, x, z) - bounds.min.y - (width ? .10f : 0), z - bounds.center.z);
        PrefabUtility.RecordPrefabInstancePropertyModifications(obj.transform);
        return obj;
    }

    private static Bounds BoundsOf(GameObject obj)
    {
        var renderers = obj.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static void ConvertMaterials(GameObject obj, Dictionary<Material, Material> conversions)
    {
        foreach (var renderer in obj.GetComponentsInChildren<Renderer>())
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                var source = materials[i];
                if (source == null) continue;
                if (!conversions.TryGetValue(source, out var converted))
                {
                    var albedo = source.HasProperty("_BaseColorMap") ? source.GetTexture("_BaseColorMap") : source.mainTexture;
                    var normal = source.HasProperty("_NormalMap") ? source.GetTexture("_NormalMap") : null;
                    converted = Lit(source.name + " URP", albedo, normal, .29f);
                    if (source.HasProperty("_BaseColor")) converted.SetColor("_BaseColor", source.GetColor("_BaseColor"));
                    conversions.Add(source, converted);
                }
                materials[i] = converted;
            }
            renderer.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
    }

    private static Material Lit(string name, Texture albedo, Texture normal, float smoothness)
    {
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        material.SetTexture("_BaseMap", albedo);
        material.SetFloat("_Smoothness", smoothness);
        if (normal != null)
        {
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
        }
        AssetDatabase.CreateAsset(material, AssetDatabase.GenerateUniqueAssetPath(Folder + "/" + name + ".mat"));
        return material;
    }

    private static Light LightAt(string name, LightType type, Vector3 position, Vector3 direction,
        float intensity, float temperature)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction));
        light.type = type;
        light.intensity = intensity;
        light.useColorTemperature = true;
        light.colorTemperature = temperature;
        light.range = 14;
        light.spotAngle = 105;
        light.innerSpotAngle = 65;
        return light;
    }

    private static T Required<T>(string path) where T : UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        return asset != null ? asset : throw new InvalidOperationException("Missing required asset: " + path);
    }

    private static void EnableUrp()
    {
        var assetPath = Folder + "/Outdoor High Quality URP.asset";
        var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(assetPath);
        if (pipeline == null)
        {
            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            renderer.renderingMode = RenderingMode.ForwardPlus;
            renderer.postProcessData = Required<PostProcessData>(
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
            AssetDatabase.CreateAsset(renderer, Folder + "/Outdoor Forward Plus Renderer.asset");
            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.supportsHDR = true;
            pipeline.supportsCameraDepthTexture = true;
            pipeline.supportsCameraOpaqueTexture = true;
            pipeline.renderScale = 1.25f;
            pipeline.mainLightShadowmapResolution = 4096;
            pipeline.shadowCascadeCount = 4;
            pipeline.shadowDistance = 55;
            pipeline.colorGradingMode = ColorGradingMode.HighDynamicRange;
            pipeline.colorGradingLutSize = 65;
            var settings = new SerializedObject(pipeline);
            settings.FindProperty("m_SoftShadowsSupported").boolValue = true;
            settings.FindProperty("m_SoftShadowQuality").intValue = 3;
            settings.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.CreateAsset(pipeline, assetPath);
        }
        var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        var levels = quality.FindProperty("m_QualitySettings");
        if (!EditorPrefs.HasKey(SettingsKey))
        {
            var paths = new string[levels.arraySize + 2];
            paths[0] = AssetDatabase.GetAssetPath(GraphicsSettings.defaultRenderPipeline);
            paths[1] = QualitySettings.GetQualityLevel().ToString();
            for (int i = 0; i < levels.arraySize; i++)
                paths[i + 2] = AssetDatabase.GetAssetPath(levels.GetArrayElementAtIndex(i)
                    .FindPropertyRelative("customRenderPipeline").objectReferenceValue);
            EditorPrefs.SetString(SettingsKey, string.Join("|", paths));
        }
        for (int i = 0; i < levels.arraySize; i++)
            levels.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline").objectReferenceValue = pipeline;
        quality.ApplyModifiedPropertiesWithoutUndo();
        GraphicsSettings.defaultRenderPipeline = pipeline;
        QualitySettings.SetQualityLevel(levels.arraySize - 1, true);
        QualitySettings.renderPipeline = pipeline;
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Tools/Monkey Submission/Restore Previous Render Pipeline")]
    private static void RestorePreviousPipeline()
    {
        if (!EditorPrefs.HasKey(SettingsKey)) return;
        var paths = EditorPrefs.GetString(SettingsKey).Split('|');
        var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        var levels = quality.FindProperty("m_QualitySettings");
        for (int i = 0; i < levels.arraySize && i + 2 < paths.Length; i++)
            levels.GetArrayElementAtIndex(i).FindPropertyRelative("customRenderPipeline").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(paths[i + 2]);
        quality.ApplyModifiedPropertiesWithoutUndo();
        GraphicsSettings.defaultRenderPipeline = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(paths[0]);
        if (int.TryParse(paths[1], out int level) && level >= 0 && level < levels.arraySize)
            QualitySettings.SetQualityLevel(level, true);
        EditorPrefs.DeleteKey(SettingsKey);
        AssetDatabase.SaveAssets();
    }
}
