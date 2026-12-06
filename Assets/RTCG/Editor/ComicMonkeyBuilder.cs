using System;
using System.Collections.Generic;
using System.Linq;
using RTCG;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Builds the 15 OCT code-shader scene: three copies of the scanned monkey (the course's "duck")
/// on a paper-coloured stage, lit by one sun. Left: Ronja's halftone only. Middle: the combined
/// comic shader. Right: Adrian's outline + cel shading only.
/// </summary>
internal static class ComicMonkeyBuilder
{
    private const string ScenePath = "Assets/RTCG/Scenes/04_ComicShaders_15Oct.unity";
    private const string Materials = "Assets/RTCG/Materials/";
    private static readonly Color Backdrop = new Color(1f, .9f, .42f);   // pop-art yellow

    [MenuItem("Tools/RTCG/Build Comic Monkey Scene (15 Oct)")]
    private static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var shader = Shader.Find("RTCG/ComicMonkey");
        if (shader == null) throw new InvalidOperationException("Shader RTCG/ComicMonkey did not compile.");
        var albedo = Required<Texture2D>("Assets/Monkey/tex_u1_v1_diffuse.jpg");

        var sunColor = new Color(1f, .97f, .92f);
        const float sunIntensity = 1.25f;

        var halftone = Mat("Comic_HalftoneOnly", shader, albedo, halftoneOn: true, outline: 0, specular: false);
        var combined = Mat("Comic_Combined", shader, albedo, halftoneOn: true, outline: .45f, specular: true);
        var cel = Mat("Comic_CelOutline", shader, albedo, halftoneOn: false, outline: .45f, specular: true);
        foreach (var m in new[] { halftone, combined, cel })
        {
            // Printed wood: more saturated and posterized into a few flat tones.
            m.SetFloat("_Saturation", 1.3f);
            m.SetFloat("_Posterize", 4);
        }
        foreach (var m in new[] { halftone, combined })
        {
            // Bolder print: bigger dots (lower density), a higher threshold range, deep blue ink.
            m.SetFloat("_DotDensity", 52);
            m.SetFloat("_RemapMin", .2f);
            m.SetFloat("_RemapMax", .97f);
            m.SetColor("_InkColor", new Color(.07f, .07f, .3f));
            m.SetColor("_AmbientLight", new Color(0, .03f, .1f));
        }
        // Lighter cel shadow so the two tones read clearly instead of going muddy-black.
        cel.SetColor("_InkColor", new Color(.45f, .36f, .55f));
        cel.SetColor("_AmbientLight", new Color(0, .05f, .12f));

        // Pop-art floor: red Ben-Day dots printed flat (not tinted by the floor colour) on yellow.
        // The floor's base colour is solved so that, once lit by the sun, it equals the backdrop exactly.
        var ground = Mat("Comic_Ground", shader, null, halftoneOn: true, outline: 0, specular: false);
        var lit = sunColor.linear * sunIntensity;
        var groundBase = new Color(Backdrop.linear.r / lit.r, Backdrop.linear.g / lit.g, Backdrop.linear.b / lit.b).gamma;
        ground.SetColor("_BaseColor", groundBase);
        ground.SetColor("_InkColor", new Color(.97f, .48f, .48f));   // paler red so the floor stays behind the monkeys
        ground.SetFloat("_InkTint", 1);
        ground.SetColor("_AmbientLight", Color.black);
        ground.SetFloat("_WorldDots", 1);      // dots printed on the ground: they move and shrink with perspective
        ground.SetFloat("_DotDensity", 6);     // dots per metre
        ground.SetFloat("_ShadowLift", .55f);  // cast shadows become big merging dots instead of solid ink
        // Inverted remap: the threshold is highest in the cell centre, so ink lands there as round dots.
        // (The normal direction puts ink in the corners, which reads as little four-pointed stars.)
        ground.SetFloat("_RemapMin", 1f);
        ground.SetFloat("_RemapMax", .24f);   // small dots in the light
        ground.SetFloat("_AnchorDots", 0); // the floor is huge: plain screen-space dots read better there
        EditorUtility.SetDirty(ground);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.transform.rotation = Quaternion.Euler(38, -35, 0);
        sun.intensity = sunIntensity;
        sun.color = sunColor;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 1;
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.25f, .24f, .28f);
        RenderSettings.skybox = null;
        // Seamless backdrop: fog fades the dotted floor into the backdrop colour before it reaches the
        // horizon, so there is no visible edge where the floor ends (a printed page, not a set).
        // HDRP: the shader reads the sun and this fog from RtcgShaderLight.
        RenderSettings.fog = false;
        var shaderLight = sun.gameObject.AddComponent<RtcgShaderLight>();
        shaderLight.brightness = sunIntensity;
        shaderLight.fog = true;
        shaderLight.fogColor = Backdrop;
        shaderLight.fogStart = 8;
        shaderLight.fogEnd = 30;
        HdrpFlatScene.Volume("Assets/RTCG/Materials/Comic flat colour volume.asset");

        var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "Paper floor";
        floor.transform.localScale = Vector3.one * 20;
        floor.GetComponent<Renderer>().sharedMaterial = ground;

        var prefab = Required<GameObject>("Assets/Monkey/Monkey.prefab");
        var smooth = new Dictionary<Mesh, Mesh>();
        var monkeys = new List<GameObject>();
        var turntables = new List<Turntable>();
        var setups = new (string name, Material material, float x)[]
        {
            ("Monkey - Ronja halftone", halftone, -1.45f),
            ("Monkey - combined comic", combined, 0),
            ("Monkey - Adrian outline + cel", cel, 1.45f),
        };
        foreach (var (name, material, x) in setups)
        {
            var pivot = new GameObject(name);
            pivot.transform.position = new Vector3(x, 0, 0);
            var monkey = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            monkey.transform.SetParent(pivot.transform, false);
            monkey.transform.localRotation = Quaternion.Euler(0, 160, 0);
            var bounds = BoundsOf(monkey);
            monkey.transform.localScale *= 1.0f / bounds.size.y;   // one metre tall
            bounds = BoundsOf(monkey);
            monkey.transform.position += new Vector3(x - bounds.center.x, -bounds.min.y, -bounds.center.z);

            foreach (var renderer in monkey.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                Array.Fill(materials, material);
                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = ShadowCastingMode.On;
            }
            foreach (var filter in monkey.GetComponentsInChildren<MeshFilter>())
            {
                if (!smooth.TryGetValue(filter.sharedMesh, out var baked))
                    smooth[filter.sharedMesh] = baked = BakeSmoothNormals(filter.sharedMesh);
                filter.sharedMesh = baked;
            }
            PrefabUtility.RecordPrefabInstancePropertyModifications(monkey);
            var turntable = pivot.AddComponent<Turntable>();
            turntable.degreesPerSecond = 12;
            turntables.Add(turntable);
            monkeys.Add(pivot);
        }

        var camera = new GameObject("Main Camera").AddComponent<Camera>();
        camera.tag = "MainCamera";
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Backdrop;
        camera.fieldOfView = 30;
        camera.nearClipPlane = .05f;
        camera.farClipPlane = 100;
        HdrpFlatScene.Camera(camera, Backdrop);   // keep the flat printed colours
        camera.gameObject.AddComponent<AudioListener>();
        var orbit = camera.gameObject.AddComponent<OrbitCamera>();
        orbit.target = new Vector3(0, .5f, 0);
        orbit.distance = 5.2f;
        orbit.yaw = 0;
        orbit.pitch = 20;   // looking down: the horizon sits above the frame, so the dotted floor is the whole page
        orbit.minDistance = .8f;
        orbit.maxDistance = 20;
        orbit.SnapToTarget();
        camera.transform.SetPositionAndRotation(
            orbit.target + Quaternion.Euler(orbit.pitch, orbit.yaw, 0) * new Vector3(0, 0, -orbit.distance),
            Quaternion.Euler(orbit.pitch, orbit.yaw, 0));

        var showcase = camera.gameObject.AddComponent<ComicShowcase>();
        showcase.orbit = orbit;
        showcase.monkeys = monkeys.ToArray();
        showcase.turntables = turntables.ToArray();
        showcase.captions = new[] { "Ronja: halftone", "Combined: comic monkey", "Adrian: outline + cel" };

        EditorSceneManager.SaveScene(scene, ScenePath);
        AddToBuildSettings();
        AssetDatabase.SaveAssets();
    }

    private static Material Mat(string name, Shader shader, Texture albedo, bool halftoneOn, float outline, bool specular)
    {
        string path = Materials + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        material.SetTexture("_BaseMap", albedo);
        material.SetFloat("_Halftone", halftoneOn ? 1 : 0);
        if (halftoneOn) material.EnableKeyword("_HALFTONE_ON");
        else material.DisableKeyword("_HALFTONE_ON");
        material.SetFloat("_OutlineWidth", outline);
        material.SetColor("_SpecularColor", specular ? new Color(1, .97f, .9f) : Color.black);
        EditorUtility.SetDirty(material);
        return material;
    }

    /// <summary>
    /// Copies the mesh and stores, in UV3, the average normal of every vertex position. The scan is
    /// split along its UV seams, so vertices at the same spot have different normals; the outline
    /// pass pushes along these averaged normals so the inflated hull does not crack open.
    /// </summary>
    private static Mesh BakeSmoothNormals(Mesh source)
    {
        var mesh = UnityEngine.Object.Instantiate(source);
        mesh.name = source.name + " (smooth outline normals)";
        var vertices = mesh.vertices;
        var normals = mesh.normals;
        var sums = new Dictionary<Vector3Int, Vector3>();
        Vector3Int Key(Vector3 v) => Vector3Int.RoundToInt(v * 10000f);
        for (int i = 0; i < vertices.Length; i++)
        {
            var key = Key(vertices[i]);
            sums[key] = sums.TryGetValue(key, out var sum) ? sum + normals[i] : normals[i];
        }
        var smooth = vertices.Select(v =>
        {
            var n = sums[Key(v)].normalized;
            return new Vector4(n.x, n.y, n.z, 1);
        }).ToList();
        mesh.SetUVs(3, smooth);

        string path = "Assets/RTCG/Generated/" + source.name + "_SmoothOutlineNormals.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static void AddToBuildSettings()
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == ScenePath)) return;
        int after = scenes.FindIndex(s => s.path.Contains("03_ShaderGraph"));
        scenes.Insert(after >= 0 ? after + 1 : scenes.Count, new EditorBuildSettingsScene(ScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    private static Bounds BoundsOf(GameObject obj)
    {
        var renderers = obj.GetComponentsInChildren<Renderer>();
        var bounds = renderers[0].bounds;
        foreach (var r in renderers) bounds.Encapsulate(r.bounds);
        return bounds;
    }

    private static T Required<T>(string path) where T : UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        return asset != null ? asset : throw new InvalidOperationException("Missing required asset: " + path);
    }
}
