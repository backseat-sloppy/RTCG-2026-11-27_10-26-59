#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RTCG
{
    /// <summary>
    /// Tools > RTCG > Measure 29 Oct Optimisation: opens the HDRP optimisation scene, plays it, and measures
    /// FPS and triangles for LOD off/on with GPU instancing off/on. Writes Pictorial/29Oct_Optimisation_measurements.md.
    /// </summary>
    public sealed class OptimizationMeasure : MonoBehaviour
    {
        private const string Scene = "Assets/RTCG/Scenes/05b_Optimization_HDRP_29Oct.unity";
        private const string Flag = "RTCG.MeasureOptimisation";

        [MenuItem("Tools/RTCG/Measure 29 Oct Optimisation")]
        private static void Run()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(Scene);
            SessionState.SetBool(Flag, true);
            EditorApplication.EnterPlaymode();
        }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Flag, false)) return;
                SessionState.SetBool(Flag, false);
                new GameObject("Optimisation measure").AddComponent<OptimizationMeasure>();
            };
        }

        private IEnumerator Start()
        {
            RTCGHud.Visible = false;
            var lab = FindAnyObjectByType<MonkeyOptimizationLab>();
            var apply = typeof(MonkeyOptimizationLab).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic);
            var modes = new[]
            {
                ("GameObjects, LOD off", false, false),
                ("GameObjects + LODGroup", true, false),
                ("GPU instancing, LOD off", false, true),
                ("GPU instancing + LODGroup", true, true),
            };
            var table = new StringBuilder("| Mode | FPS | Triangles (Stats) | Visible mesh triangles | Draw calls |\n|---|---|---|---|---|\n");
            yield return new WaitForSeconds(2f);
            foreach (var (name, lod, instancing) in modes)
            {
                lab.lodOn = lod;
                lab.instancingOn = instancing;
                lab.colourByLod = false;
                apply.Invoke(lab, null);
                yield return new WaitForSeconds(2f);   // settle

                int frames = 0; float time = 0; long tris = 0; long batches = 0;
                while (time < 4f)
                {
                    yield return null;
                    frames++; time += Time.unscaledDeltaTime;
                    tris += UnityStats.triangles; batches += UnityStats.drawCalls;
                }
                // Triangles of the meshes the camera drew, each counted once.
                long visible = 0;
                foreach (var r in lab.GetComponentsInChildren<MeshRenderer>())
                    if (r.isVisible) visible += r.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0) / 3;
                ScreenCapture.CaptureScreenshot(Path.Combine(System.Environment.GetEnvironmentVariable("TEMP"),
                    "rtcg_opt_" + (lod ? "lod" : "nolod") + (instancing ? "_inst" : "") + ".png"));
                string row = $"| {name} | {frames / time:0} | {tris / frames / 1e6:0.0} M | {visible / 1e6:0.00} M | {batches / frames} |";
                table.AppendLine(row);
                Debug.Log("[Optimisation] " + row);
            }

            lab.lodOn = true; lab.instancingOn = false; apply.Invoke(lab, null);
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Pictorial", "29Oct_Optimisation_measurements.md"));
            File.WriteAllText(path, table.ToString());
            Debug.Log("[Optimisation] Saved " + path);
            RTCGHud.Visible = true;
            EditorApplication.ExitPlaymode();
        }
    }
}
#endif
