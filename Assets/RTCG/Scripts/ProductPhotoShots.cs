#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace RTCG
{
    /// <summary>
    /// Tools > RTCG > Capture > Product Photo Shots (Play mode): in the ocean Product Photo scene, saves the
    /// scene camera's view plus two close-ups of the glass monkey to Pictorial/17Sep_ProductPhoto_*.png.
    /// </summary>
    public sealed class ProductPhotoShots : MonoBehaviour
    {
        [MenuItem("Tools/RTCG/Capture/Product Photo Shots (Play mode)")]
        private static void Capture()
        {
            if (!EditorApplication.isPlaying) { Debug.LogWarning("[Product photo] Enter Play mode first."); return; }
            new GameObject("Product photo shots").AddComponent<ProductPhotoShots>();
        }

        private IEnumerator Start()
        {
            RTCGHud.Visible = false;
            var cam = Camera.main.transform;
            var turntable = GameObject.Find("Turntable").transform;
            var renderers = turntable.GetComponentsInChildren<Renderer>();
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            float size = b.size.magnitude;
            Vector3 home = cam.position;
            Quaternion homeRotation = cam.rotation;

            yield return Shot("1_wide");

            // Close-ups: in front of the monkey (towards the scene camera), then low from the side.
            Vector3 toCamera = Vector3.ProjectOnPlane(home - b.center, Vector3.up).normalized;
            var angles = new[] { (0f, 12f, 1.25f, "2_closeup"), (55f, 4f, 1.1f, "3_low_three_quarter") };
            foreach (var (yaw, pitch, distance, label) in angles)
            {
                Vector3 dir = Quaternion.AngleAxis(yaw, Vector3.up) * toCamera;
                dir = Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, dir)) * dir;
                cam.position = b.center + dir * size * distance;
                cam.LookAt(b.center + Vector3.up * size * .05f);
                yield return new WaitForSeconds(1.5f);   // let exposure and the water settle
                yield return Shot(label);
            }

            cam.SetPositionAndRotation(home, homeRotation);
            RTCGHud.Visible = true;
            Destroy(gameObject);
        }

        private static IEnumerator Shot(string label)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture(1);
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Pictorial"));
            string path = Path.Combine(dir, $"17Sep_ProductPhoto_{label}.png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
            Debug.Log("[Product photo] Saved " + path);
        }
    }
}
#endif
