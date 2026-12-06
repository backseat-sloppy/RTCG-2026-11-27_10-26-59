using System.Linq;
using RTCG;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// 08 Oct Shader Graph scene: adds a third monkey made of Mads' Shader Graphs from the ocean product photo
/// (GlassShell outside, LiquidShader inside, sloshed by OceanLiquid) next to the hologram and the original.
/// </summary>
internal static class LiquidMonkeyBuilder
{
    private const string ScenePath = "Assets/RTCG/Scenes/03_ShaderGraph_08Oct.unity";
    private const string Name = "Monkey (liquid Shader Graph)";

    [MenuItem("Tools/RTCG/Add Liquid Monkey to 08 Oct Shader Graph")]
    private static void Build()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var old = GameObject.Find(Name) ?? GameObject.Find("Monkey (liquid Shader Graph, Mads)");
        if (old != null) Object.DestroyImmediate(old);

        var original = GameObject.Find("Monkey (original, for comparison)");
        var glass = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Glass.mat");
        var liquid = ScaledLiquid(original);

        var monkey = Object.Instantiate(original);
        monkey.name = Name;
        var p = original.transform.position;
        monkey.transform.SetPositionAndRotation(new Vector3(-p.x, p.y, p.z), original.transform.rotation);

        foreach (var shell in monkey.GetComponentsInChildren<MeshRenderer>())
        {
            shell.sharedMaterials = Enumerable.Repeat(glass, shell.sharedMaterials.Length).ToArray();
            // The liquid is a copy of the mesh just inside the glass, like in the ocean scene.
            var inside = new GameObject("Liquid");
            inside.transform.SetParent(shell.transform, false);
            inside.transform.localScale = Vector3.one * .99116f;
            inside.AddComponent<MeshFilter>().sharedMesh = shell.GetComponent<MeshFilter>().sharedMesh;
            inside.AddComponent<MeshRenderer>().sharedMaterial = liquid;
            // No ocean here: it uses its fallback waves, scaled like the material.
            inside.AddComponent<OceanLiquid>().fallbackAmplitude = .06f * sizeRatio;
        }

        // Spin it and label it like the other two.
        var showcase = Object.FindAnyObjectByType<ShaderShowcase>();
        var anchor = new GameObject("Label anchor").transform;
        anchor.SetParent(monkey.transform, false);
        anchor.position = monkey.transform.position + Vector3.up * .16582298f;
        Undo.RecordObject(showcase, "Liquid monkey");
        // Re-running: drop the entries of the monkey destroyed above.
        showcase.spinners = showcase.spinners.Take(2).ToArray();
        showcase.labelAnchors = showcase.labelAnchors.Take(2).ToArray();
        showcase.labels = showcase.labels.Take(2).ToArray();
        showcase.spinners = showcase.spinners.Append(monkey.transform).ToArray();
        showcase.labelAnchors = showcase.labelAnchors.Append(anchor).ToArray();
        showcase.labels = showcase.labels.Append("Shader Graph: liquid in glass").ToArray();

        // Centre the camera on the row of three.
        var orbit = Camera.main.GetComponent<OrbitCamera>();
        Undo.RecordObject(orbit, "Liquid monkey");
        orbit.target = new Vector3(0, orbit.target.y, orbit.target.z);
        orbit.distance = .85f;

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static float sizeRatio = 1;

    // Size of a mesh in the world, whatever way it is rotated.
    private static float Size(MeshFilter filter) =>
        filter.sharedMesh.bounds.size.magnitude * filter.transform.lossyScale.x;

    /// <summary>
    /// Mads' liquid works in world units (wave height, wavelength, foam width in metres), tuned for the
    /// ~30x scaled monkey in the ocean scene. Here the monkey is real size, so the same numbers give huge waves.
    /// This makes a copy of his material with every length scaled by monkey height here / height there.
    /// </summary>
    private static Material ScaledLiquid(GameObject monkeyHere)
    {
        const string oceanScene = "Assets/Scenes/Product Photo.unity";
        var source = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/LiquidShader mat.mat");

        float hereHeight = monkeyHere.GetComponentsInChildren<MeshFilter>().Select(Size).Max();
        var ocean = EditorSceneManager.OpenScene(oceanScene, OpenSceneMode.Additive);
        float thereHeight = Object.FindObjectsByType<OceanLiquid>(FindObjectsSortMode.None)
            .Select(l => Size(l.GetComponent<MeshFilter>())).DefaultIfEmpty(5).Max();
        EditorSceneManager.CloseScene(ocean, true);
        sizeRatio = hereHeight / thereHeight;

        const string path = "Assets/RTCG/Materials/LiquidShader_08Oct_small.mat";
        AssetDatabase.DeleteAsset(path);
        var material = new Material(source);
        foreach (var length in new[] { "_WaveAmplitude", "_Wavelength", "_FoamWidth", "_RippleHeight", "_DepthFade" })
            material.SetFloat(length, source.GetFloat(length) * sizeRatio);
        material.SetFloat("_RippleScale", source.GetFloat("_RippleScale") / sizeRatio);   // a frequency, not a length
        AssetDatabase.CreateAsset(material, path);
        Debug.Log($"[Liquid monkey] monkey size {hereHeight:0.000} m here and {thereHeight:0.00} m in the ocean scene: lengths x{sizeRatio:0.0000}");
        return material;
    }
}
