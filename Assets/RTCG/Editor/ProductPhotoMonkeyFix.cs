using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Product Photo (ocean) scene: the glass monkey on the turntable had been rotated onto its head.
/// This resets the pose overrides inside the Turntable prefab (its own pose is the upright, sitting monkey),
/// keeps the size, and stands the turntable on top of the cube in the water.
/// </summary>
internal static class ProductPhotoMonkeyFix
{
    private const string ScenePath = "Assets/Scenes/Product Photo.unity";

    [MenuItem("Tools/RTCG/Fix Product Photo Monkey Pose")]
    private static void Fix()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.OpenScene(ScenePath);
        var turntable = GameObject.Find("Turntable").transform;
        var meshes = turntable.GetComponentsInChildren<MeshFilter>();
        float sizeBefore = meshes.Max(f => f.sharedMesh.bounds.size.magnitude * f.transform.lossyScale.x);

        // Back to the prefab's pose for everything inside the turntable.
        foreach (var t in turntable.GetComponentsInChildren<Transform>().Where(t => t != turntable))
            foreach (var property in new[] { "m_LocalPosition", "m_LocalRotation", "m_LocalScale", "m_LocalEulerAnglesHint" })
            {
                var so = new SerializedObject(t);
                var p = so.FindProperty(property);
                if (p != null && p.prefabOverride) PrefabUtility.RevertPropertyOverride(p, InteractionMode.AutomatedAction);
            }

        // Upright turntable, same size as before.
        turntable.rotation = Quaternion.Euler(0, turntable.eulerAngles.y, 0);
        float sizeNow = meshes.Max(f => f.sharedMesh.bounds.size.magnitude * f.transform.lossyScale.x);
        turntable.localScale *= sizeBefore / sizeNow;

        // Feet on the cube, centred on it.
        var cube = GameObject.Find("Cube inverse").GetComponent<Renderer>().bounds;
        var bounds = Bounds(turntable);
        turntable.position += new Vector3(cube.center.x - bounds.center.x, cube.max.y - bounds.min.y, cube.center.z - bounds.center.z);

        // Spin round the monkey's own centre: move the pivot under it.
        bounds = Bounds(turntable);
        var children = turntable.Cast<Transform>().ToArray();
        var offset = new Vector3(bounds.center.x - turntable.position.x, 0, bounds.center.z - turntable.position.z);
        turntable.position += offset;
        foreach (var c in children) c.position -= offset;

        Debug.Log($"[Product photo] monkey upright on the cube, scale {turntable.localScale.x:0.00}");
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static Bounds Bounds(Transform root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        var b = renderers[0].bounds;
        foreach (var r in renderers) b.Encapsulate(r.bounds);
        return b;
    }
}
