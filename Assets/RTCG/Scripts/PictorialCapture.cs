using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace RTCG
{
    /// <summary>
    /// Saves full-resolution screenshots for the pictorial into &lt;project&gt;/Pictorial/.
    ///   P        = clean shot (HUD hidden)
    ///   Shift+P  = shot with the HUD (shows the numbers / settings)
    /// Shots are taken at the Game view resolution (set it to 1920x1080 for full-HD shots).
    /// </summary>
    public class PictorialCapture : MonoBehaviour
    {
        public static string Folder => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Pictorial"));
        public static string LastSaved;
        bool m_Busy;
        float m_FlashUntil;

        void Update()
        {
            var k = Keyboard.current;
            if (k == null || m_Busy) return;
            if (k.pKey.wasPressedThisFrame)
            {
                bool withHud = k.leftShiftKey.isPressed || k.rightShiftKey.isPressed;
                StartCoroutine(Capture(withHud));
            }
        }

        public IEnumerator Capture(bool withHud, string label = null)
        {
            m_Busy = true;
            bool hudWas = RTCGHud.Visible;
            RTCGHud.Visible = withHud;
            yield return null;                       // let a frame render with the HUD state applied
            yield return new WaitForEndOfFrame();
            // Native resolution only: HDRP renders super-sampled captures without exposure history,
            // which over-exposes scenes using automatic exposure. Set the Game view to 1920x1080 instead.
            var tex = ScreenCapture.CaptureScreenshotAsTexture(1);
            Directory.CreateDirectory(Folder);
            string scene = SceneManager.GetActiveScene().name;
            string name = $"{scene}_{(label ?? (withHud ? "hud" : "clean"))}_{System.DateTime.Now:HHmmss}.png";
            LastSaved = Path.Combine(Folder, name);
            File.WriteAllBytes(LastSaved, tex.EncodeToPNG());
            Destroy(tex);
            RTCGHud.Visible = hudWas;
            m_FlashUntil = Time.unscaledTime + 1.5f;
            Debug.Log("[Pictorial] Saved " + LastSaved);
            m_Busy = false;
        }

        void OnGUI()
        {
            if (Time.unscaledTime < m_FlashUntil && LastSaved != null)
                GUI.Label(new Rect(12, Screen.height - 30, 900, 24), "<color=#7CFC7C>Saved " + Path.GetFileName(LastSaved) + "</color>",
                    new GUIStyle(GUI.skin.label) { richText = true, fontSize = 14 });
        }
    }
}
