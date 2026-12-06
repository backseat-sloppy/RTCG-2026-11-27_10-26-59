using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

namespace RTCG
{
    /// <summary>
    /// 15 OCT - code shaders. Presents the three comic monkeys (Ronja's halftone, the combination,
    /// Adrian's outline + cel shading) and toggles the shader quirks live for the pictorial.
    /// 1 overview, 2-4 close-up of each monkey, A anchored / screen-space dots, T turntables, H labels,
    /// P saves a clean frame (no labels) to the Pictorial folder.
    /// Right drag orbits, scroll zooms (OrbitCamera).
    /// </summary>
    public class ComicShowcase : MonoBehaviour
    {
        public OrbitCamera orbit;
        public GameObject[] monkeys;       // left to right
        public string[] captions;
        public Turntable[] turntables;
        public Vector3 overviewTarget = new Vector3(0, .5f, 0);
        public float overviewDistance = 5.2f;
        public float closeUpDistance = 2.6f;

        private Material[] materials;
        private bool anchored = true, spinning = true, labels = true, capturing;
        public static bool HideHelp;   // set by the showcase recorder
        private string toast;
        private float toastTime = -10;

        private void Start()
        {
            // Runtime copies, so toggling in Play mode never edits the material assets.
            var list = new System.Collections.Generic.List<Material>();
            foreach (var monkey in monkeys)
                foreach (var renderer in monkey.GetComponentsInChildren<Renderer>())
                    list.AddRange(renderer.materials);
            materials = list.ToArray();
        }

        private void Update()
        {
            var k = Keyboard.current;
            if (k == null) return;
            if (k.digit1Key.wasPressedThisFrame) Frame(overviewTarget, overviewDistance, "Overview");
            for (int i = 0; i < monkeys.Length && i < 3; i++)
                if (k[Key.Digit2 + i].wasPressedThisFrame)
                    Frame(BoundsOf(monkeys[i]).center, closeUpDistance, captions[i]);
            if (k.aKey.wasPressedThisFrame)
            {
                anchored = !anchored;
                foreach (var m in materials) m.SetFloat("_AnchorDots", anchored ? 1 : 0);
                Show(anchored ? "Dots anchored to the monkey" : "Dots in plain screen space (Ronja)");
            }
            if (k.tKey.wasPressedThisFrame)
            {
                spinning = !spinning;
                foreach (var t in turntables) t.enabled = spinning;
                Show(spinning ? "Turntables on" : "Turntables off");
            }
            if (k.hKey.wasPressedThisFrame) labels = !labels;
            if (k.pKey.wasPressedThisFrame && !capturing) StartCoroutine(Capture());
        }

        private IEnumerator Capture()
        {
            capturing = true;            // hides all overlay text for this frame
            yield return new WaitForEndOfFrame();
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Pictorial"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, $"04_ComicShaders_15Oct_{System.DateTime.Now:HHmmss}.png");
            File.WriteAllBytes(path, shot.EncodeToPNG());
            Destroy(shot);
            capturing = false;
            Show("Saved " + Path.GetFileName(path));
            Debug.Log("[Pictorial] Saved " + path);
        }

        private void Frame(Vector3 target, float distance, string name)
        {
            orbit.target = target;
            orbit.distance = distance;
            Show(name);
        }

        private static Bounds BoundsOf(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var r in renderers) bounds.Encapsulate(r.bounds);
            return bounds;
        }

        private void Show(string message)
        {
            toast = message;
            toastTime = Time.unscaledTime;
        }

        private void OnGUI()
        {
            if (capturing) return;
            var cam = Camera.main;
            float scale = Mathf.Max(1, Screen.height / 720f);
            var previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * previous;
            var style = new GUIStyle(GUI.skin.label)
                { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperCenter, richText = true };

            if (labels && cam != null)
            {
                for (int i = 0; i < monkeys.Length && i < captions.Length; i++)
                {
                    var bounds = BoundsOf(monkeys[i]);
                    var screen = cam.WorldToScreenPoint(new Vector3(bounds.center.x, bounds.min.y, bounds.center.z));
                    if (screen.z <= 0) continue;
                    var p = new Vector2(screen.x / scale, (Screen.height - screen.y) / scale);
                    GUI.Label(new Rect(p.x - 120, p.y + 8, 240, 24), $"<color=#2a1d33>{captions[i]}</color>", style);
                }
                var help = new GUIStyle(style) { fontSize = 12, fontStyle = FontStyle.Normal, alignment = TextAnchor.UpperLeft };
                if (!HideHelp) GUI.Label(new Rect(14, 10, 520, 22),
                    "<color=#2a1d33><b>1</b> overview  <b>2-4</b> close-ups  <b>A</b> anchor dots  <b>T</b> turntables  <b>H</b> labels  <b>P</b> save image  <b>RMB</b> orbit</color>", help);
            }

            float age = Time.unscaledTime - toastTime;
            if (!string.IsNullOrEmpty(toast) && age < 1.6f)
            {
                float w = Screen.width / scale;
                var old = GUI.color;
                GUI.color = new Color(1, 1, 1, Mathf.Clamp01((1.6f - age) / .4f));
                GUI.Label(new Rect(w / 2 - 200, 40, 400, 26), $"<color=#2a1d33>{toast}</color>", style);
                GUI.color = old;
            }
            GUI.matrix = previous;
        }
    }
}
