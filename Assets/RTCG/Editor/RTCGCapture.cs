#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RTCG.EditorTools
{
    /// <summary>Full-resolution screenshots of the Unity editor for the pictorial (Tools > RTCG > Capture).</summary>
    public static class RTCGCapture
    {
        [MenuItem("Tools/RTCG/Capture/Editor Screenshot (full resolution)")]
        public static void CaptureEditor()
        {
            // wait two editor ticks so the menu has closed before reading the screen
            EditorApplication.delayCall += () => EditorApplication.delayCall += () =>
            {
                Rect r = EditorGUIUtility.GetMainWindowPosition();
                int w = Mathf.RoundToInt(r.width * EditorGUIUtility.pixelsPerPoint);
                int h = Mathf.RoundToInt(r.height * EditorGUIUtility.pixelsPerPoint);
                var px = UnityEditorInternal.InternalEditorUtility.ReadScreenPixel(r.position * EditorGUIUtility.pixelsPerPoint, w, h);
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
                tex.SetPixels(px);
                tex.Apply();
                string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Pictorial"));
                Directory.CreateDirectory(dir);
                string scene = SceneManager.GetActiveScene().name;
                string path = Path.Combine(dir, $"Editor_{(string.IsNullOrEmpty(scene) ? "Untitled" : scene)}_{System.DateTime.Now:HHmmss}.png");
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
                Debug.Log("[Pictorial] Saved " + path);
            };
        }

        [MenuItem("Tools/RTCG/Capture/Open Pictorial Folder")]
        static void OpenFolder()
        {
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Pictorial"));
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }
    }
}
#endif
