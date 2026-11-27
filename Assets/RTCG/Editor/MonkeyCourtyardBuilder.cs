using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using UnityEngine.SceneManagement;

internal static class MonkeyCourtyardBuilder
{
    private const string Folder = "Assets/MonkeyCourtyard";
    private const string ScenePath = Folder + "/MonkeyCourtyard.unity";
    private const string RuinsPath = Folder + "/MonkeyRuins.unity";

    [MenuItem("Tools/Monkey Courtyard/Clear Grass Around Monkey")]
    private static void ClearForegroundGrass()
    {
        var scene = SceneManager.GetActiveScene();
        if (scene.name != "MonkeyTerrain")
            return;
        var monkey = GameObject.Find("Monkey — original textured scan");
        var camera = Camera.main;
        if (monkey == null || camera == null)
            return;
        Vector3 start = camera.transform.position;
        Vector3 end = monkey.transform.position;
        Vector2 line = new Vector2(end.x - start.x, end.z - start.z);
        foreach (var terrain in Terrain.activeTerrains)
        {
            var data = terrain.terrainData;
            var origin = terrain.transform.position;
            const float margin = 2.1f;
            if (data.detailWidth == 0 || data.detailHeight == 0 ||
                origin.x > Mathf.Max(start.x, end.x) + margin ||
                origin.z > Mathf.Max(start.z, end.z) + margin ||
                origin.x + data.size.x < Mathf.Min(start.x, end.x) - margin ||
                origin.z + data.size.z < Mathf.Min(start.z, end.z) - margin)
                continue;
            float stepX = data.size.x / data.detailWidth;
            float stepZ = data.size.z / data.detailHeight;
            int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(start.x, end.x) - margin - origin.x) / stepX), 0, data.detailWidth - 1);
            int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(start.z, end.z) - margin - origin.z) / stepZ), 0, data.detailHeight - 1);
            int x1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(start.x, end.x) + margin - origin.x) / stepX), 0, data.detailWidth);
            int z1 = Mathf.Clamp(Mathf.CeilToInt((Mathf.Max(start.z, end.z) + margin - origin.z) / stepZ), 0, data.detailHeight);
            if (x1 <= x0 || z1 <= z0)
                continue;
            float centerX = origin.x + (x0 + .5f) * stepX;
            float centerZ = origin.z + (z0 + .5f) * stepZ;
            if (centerX > Mathf.Max(start.x, end.x) + margin + stepX ||
                centerZ > Mathf.Max(start.z, end.z) + margin + stepZ)
                continue;

            var copy = UnityEngine.Object.Instantiate(data);
            AssetDatabase.CreateAsset(copy, AssetDatabase.GenerateUniqueAssetPath(Folder + "/Monkey clearing terrain.asset"));
            for (int layer = 0; layer < copy.detailPrototypes.Length; layer++)
            {
                var density = copy.GetDetailLayer(x0, z0, x1 - x0, z1 - z0, layer);
                for (int z = 0; z < z1 - z0; z++)
                for (int x = 0; x < x1 - x0; x++)
                {
                    var point = new Vector2(centerX + x * stepX - start.x, centerZ + z * stepZ - start.z);
                    float along = Mathf.Clamp01(Vector2.Dot(point, line) / Mathf.Max(.001f, line.sqrMagnitude));
                    float distance = (point - along * line).magnitude;
                    float keep = Mathf.InverseLerp(1.1f, 2.1f, distance);
                    density[z, x] = Mathf.RoundToInt(density[z, x] * keep);
                }
                copy.SetDetailLayer(x0, z0, layer, density);
            }
            terrain.terrainData = copy;
            PrefabUtility.RecordPrefabInstancePropertyModifications(terrain);
            if (terrain.TryGetComponent<TerrainCollider>(out var collider))
            {
                collider.terrainData = copy;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
            }
            terrain.Flush();
            EditorUtility.SetDirty(copy);
        }
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    [MenuItem("Tools/Monkey Courtyard/Build or Open Terrain Scene")]
    private static void BuildTerrain()
    {
        const string source = "Assets/TerrainDemoScene_HDRP/Scenes/TerrainDemoScene.unity";
        const string destination = Folder + "/MonkeyTerrain.unity";
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(destination) != null)
        {
            EditorSceneManager.OpenScene(destination);
            return;
        }
        var monkey = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Monkey/Monkey.prefab");
        if (monkey == null || AssetDatabase.LoadAssetAtPath<SceneAsset>(source) == null)
            throw new InvalidOperationException("The terrain demo and monkey prefab must both be imported.");

        var scene = EditorSceneManager.OpenScene(source);
        var camera = Camera.main;
        var direction = Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up).normalized;
        var course = camera.transform.position + direction * 4f;
        float Ground(Vector3 point)
        {
            foreach (var terrain in Terrain.activeTerrains)
            {
                var local = point - terrain.transform.position;
                var size = terrain.terrainData.size;
                if (local.x >= 0 && local.z >= 0 && local.x <= size.x && local.z <= size.z)
                    return terrain.SampleHeight(point) + terrain.transform.position.y;
            }
            throw new InvalidOperationException("No terrain was found below the selected camera position.");
        }
        course.y = Ground(course);
        var subject = (GameObject)PrefabUtility.InstantiatePrefab(monkey);
        subject.name = "Monkey — original textured scan";
        subject.transform.rotation = Quaternion.LookRotation(direction) * Quaternion.Euler(0, 150, 0);
        var renderers = subject.GetComponentsInChildren<Renderer>();
        var bounds = WorldBounds(renderers);
        subject.transform.localScale *= 1.05f / bounds.size.y;
        bounds = WorldBounds(renderers);
        subject.transform.position += course - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

        var virtualCameras = GameObject.Find("VirtualCameras");
        if (virtualCameras != null)
            virtualCameras.SetActive(false);
        foreach (var behaviour in camera.GetComponents<MonoBehaviour>())
            if (behaviour != null && behaviour.GetType().Name == "CinemachineBrain")
                behaviour.enabled = false;
        Vector3 right = Vector3.Cross(Vector3.up, direction);
        Vector3 eye = course - direction * 3.75f - right * .65f;
        eye.y = Mathf.Max(Ground(eye) + .95f, course.y + .89f);
        camera.transform.position = eye;
        camera.transform.LookAt(course + Vector3.up * .57f);
        camera.usePhysicalProperties = true;
        camera.focalLength = 43;
        camera.aperture = 5.6f;
        camera.focusDistance = Vector3.Distance(eye, course + Vector3.up * .64f);
        camera.nearClipPlane = .04f;

        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, AssetDatabase.GenerateUniqueAssetPath(Folder + "/Terrain camera.asset"));
        var volume = new GameObject("Monkey shot — camera effects").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 50;
        volume.sharedProfile = profile;
        var dof = profile.Add<DepthOfField>();
        dof.focusMode.Override(DepthOfFieldMode.UsePhysicalCamera);
        dof.focusDistance.Override(camera.focusDistance);
        profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, destination);
        Selection.activeGameObject = subject;
    }

    [MenuItem("Tools/Monkey Courtyard/Build or Open Ruins Scene")]
    private static void BuildRuins()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(RuinsPath) != null)
        {
            EditorSceneManager.OpenScene(RuinsPath);
            return;
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Symphonie/Ruins/HDRP/Prefabs/archway_pillar02.prefab");
        if (prefab == null || AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) == null)
            throw new InvalidOperationException("The imported HDRP ruins prefab and MonkeyCourtyard scene are required.");

        var scene = EditorSceneManager.OpenScene(ScenePath);
        GameObject.Find("Courtyard architecture").SetActive(false);
        var set = new GameObject("Ruins set").transform;
        var shader = Shader.Find("HDRP/Lit");
        var earth = Surface(shader, "Dry earth", new Color32(122, 100, 74, 255), .12f, 87);
        earth.SetTextureScale("_BaseColorMap", new Vector2(24, 24));
        EditorUtility.SetDirty(earth);
        Block(set, "Dry earth", new Vector3(0, -.23f, 0), new Vector3(24, .46f, 24), earth);
        var ruin = PlaceRuin(prefab, set, "Weathered stone archway", new Vector3(1.45f, 0, 1.85f), 2.65f, -18);
        PlaceRuin(prefab, set, "Distant stonework", new Vector3(-2.1f, 0, 4.8f), 2.2f, 33);

        var camera = Camera.main;
        camera.transform.position = new Vector3(-1.35f, .79f, -3.1f);
        camera.transform.LookAt(new Vector3(.30f, .49f, .35f));
        camera.backgroundColor = new Color(.50f, .60f, .66f);
        camera.GetComponent<HDAdditionalCameraData>().backgroundColorHDR = camera.backgroundColor;
        GameObject.Find("Cool bounce fill").GetComponent<Light>().intensity = 7900;
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, RuinsPath);
        Selection.activeGameObject = ruin;
        Debug.Log("Ruins scene saved at " + RuinsPath);
    }

    private static GameObject PlaceRuin(GameObject prefab, Transform parent, string name,
        Vector3 groundCenter, float height, float yaw)
    {
        var ruin = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        ruin.name = name;
        ruin.transform.rotation = Quaternion.Euler(0, yaw, 0);
        var renderers = ruin.GetComponentsInChildren<Renderer>();
        var bounds = WorldBounds(renderers);
        ruin.transform.localScale *= height / bounds.size.y;
        bounds = WorldBounds(renderers);
        ruin.transform.position += groundCenter - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
        return ruin;
    }

    [MenuItem("Tools/Monkey Courtyard/Build or Open Scene")]
    private static void Build()
    {
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                EditorSceneManager.OpenScene(ScenePath);
            return;
        }

        var monkey = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Monkey/Monkey.prefab");
        var shader = Shader.Find("HDRP/Lit");
        if (monkey == null || shader == null)
            throw new InvalidOperationException("The Monkey prefab and HDRP/Lit shader are required.");
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets", "MonkeyCourtyard");

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var architecture = new GameObject("Courtyard architecture").transform;
        var plaster = Surface(shader, "Warm mineral plaster", new Color32(185, 157, 127, 255), 0.22f, 13);
        var stone = Surface(shader, "Weathered limestone", new Color32(149, 128, 103, 255), 0.27f, 37);
        var dark = Surface(shader, "Recessed grout", new Color32(88, 75, 64, 255), 0.15f, 71);

        Block(architecture, "Foundation", new Vector3(0, -.14f, 0), new Vector3(19, .27f, 19), dark);
        const float tile = 1.5f;
        for (int z = -4; z <= 4; z++)
        for (int x = -4; x <= 4; x++)
        {
            float offset = z % 2 == 0 ? 0 : tile * .5f;
            Block(architecture, $"Limestone paving {x},{z}",
                new Vector3(x * tile + offset, -.03f, z * tile),
                new Vector3(tile - .012f, .06f, tile - .012f), stone);
        }
        Block(architecture, "Rear plaster wall", new Vector3(-.8f, 1.4f, 3.2f),
            new Vector3(6.6f, 2.8f, .38f), plaster);
        Block(architecture, "Offset return wall", new Vector3(2.6f, 1.05f, 2.15f),
            new Vector3(.38f, 2.1f, 2.5f), plaster);
        Block(architecture, "Rear wall stone footing", new Vector3(-.8f, .07f, 2.985f),
            new Vector3(6.6f, .14f, .08f), stone);

        var subject = (GameObject)PrefabUtility.InstantiatePrefab(monkey);
        subject.name = "Monkey — original textured scan";
        subject.transform.rotation = Quaternion.Euler(0, 150, 0);
        var renderers = subject.GetComponentsInChildren<Renderer>();
        Bounds bounds = WorldBounds(renderers);
        subject.transform.localScale *= .82f / bounds.size.y;
        bounds = WorldBounds(renderers);
        subject.transform.position += new Vector3(-bounds.center.x, .004f - bounds.min.y, -bounds.center.z);

        var cameraObject = new GameObject("Main Camera");
        cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        cameraObject.AddComponent<HDAdditionalCameraData>();
        cameraObject.AddComponent<AudioListener>();
        camera.usePhysicalProperties = true;
        camera.focalLength = 45;
        camera.aperture = 5.6f;
        camera.nearClipPlane = .05f;
        camera.allowHDR = true;
        cameraObject.transform.position = new Vector3(-1.7f, .82f, -2.9f);
        Vector3 lookAt = new Vector3(.16f, .48f, .12f);
        cameraObject.transform.LookAt(lookAt);

        var sun = LightSource("Late afternoon sun", LightType.Directional, Vector3.zero,
            Quaternion.LookRotation(new Vector3(.79f, -.53f, .37f)), 8500, 4450);
        sun.shadows = LightShadows.Soft;

        var fillPosition = new Vector3(-1.9f, 2.35f, -2.6f);
        var fill = LightSource("Cool bounce fill", LightType.Spot, fillPosition,
            Quaternion.LookRotation(new Vector3(0, .5f, 0) - fillPosition), 5200, 7900);
        fill.range = 11;
        fill.spotAngle = 100;
        fill.innerSpotAngle = 70;

        var volume = new GameObject("Courtyard camera effects").AddComponent<Volume>();
        volume.isGlobal = true;
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, AssetDatabase.GenerateUniqueAssetPath(Folder + "/Courtyard camera.asset"));
        volume.sharedProfile = profile;
        profile.Add<VisualEnvironment>(true).skyType.Override(0);
        var exposure = profile.Add<Exposure>(true);
        exposure.mode.Override(ExposureMode.Fixed);
        exposure.fixedExposure.Override(10f);
        var dof = profile.Add<DepthOfField>();
        dof.focusMode.Override(DepthOfFieldMode.UsePhysicalCamera);
        dof.focusDistance.Override(Vector3.Distance(cameraObject.transform.position, new Vector3(0, .5f, 0)));
        profile.Add<Tonemapping>().mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>();
        bloom.intensity.Override(.11f);
        bloom.threshold.Override(1.2f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene, ScenePath);
        Selection.activeGameObject = subject;
        EditorUtility.FocusProjectWindow();
        Debug.Log("Monkey Courtyard built at " + ScenePath + ". Preview it in the Game tab.");
    }

    private static Bounds WorldBounds(Renderer[] renderers)
    {
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers)
            bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static Light LightSource(string name, LightType type, Vector3 position,
        Quaternion rotation, float intensity, float temperature)
    {
        var obj = new GameObject(name);
        obj.transform.SetPositionAndRotation(position, rotation);
        var light = obj.AddComponent<Light>();
        light.type = type;
        obj.AddComponent<HDAdditionalLightData>();
        light.lightUnit = type == LightType.Directional ? LightUnit.Lux : LightUnit.Lumen;
        light.intensity = intensity;
        light.useColorTemperature = true;
        light.colorTemperature = temperature;
        return light;
    }

    private static void Block(Transform parent, string name, Vector3 position, Vector3 scale, Material material)
    {
        var block = GameObject.CreatePrimitive(PrimitiveType.Cube);
        block.name = name;
        block.transform.SetParent(parent);
        block.transform.localPosition = position;
        block.transform.localScale = scale;
        block.GetComponent<Renderer>().sharedMaterial = material;
    }

    private static Material Surface(Shader shader, string name, Color tint, float smoothness, int seed)
    {
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name + " grain" };
        var random = new System.Random(seed);
        var pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float broad = Mathf.PerlinNoise(x * .034f + seed, y * .034f);
            float grain = (float)random.NextDouble();
            float value = .80f + broad * .19f + grain * .055f;
            pixels[y * size + x] = new Color(tint.r * value, tint.g * value, tint.b * value, 1);
        }
        tex.SetPixels(pixels);
        tex.Apply(true, false);
        var mat = new Material(shader) { name = name };
        mat.SetTexture("_BaseColorMap", tex);
        mat.SetFloat("_Smoothness", smoothness);
        AssetDatabase.CreateAsset(mat, AssetDatabase.GenerateUniqueAssetPath(Folder + "/" + name + ".mat"));
        AssetDatabase.AddObjectToAsset(tex, mat);
        EditorUtility.SetDirty(mat);
        return mat;
    }
}
