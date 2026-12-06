#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.Media;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;

namespace RTCG
{
    /// <summary>
    /// Tools > RTCG > Record Showcase Video (MP4): plays the chosen scenes one after another in Play mode,
    /// presses their keys, adds captions and encodes the Game view to Pictorial/RTCG_Showcase.mp4
    /// with Unity's own H.264 encoder (1920x1080, 30 fps, ~6 Mbit/s, so well under 100 MB).
    /// Game time runs at exactly 30 fps (Time.captureFramerate), so heavy scenes still play at normal speed in the video.
    /// </summary>
    public sealed class ShowcaseRecorder : MonoBehaviour
    {
        private const int W = 1920, H = 1080, Fps = 30;
        private const string Flag = "RTCG.RecordShowcase";
        private const string FirstScene = "Assets/Scenes/Product Photo.unity";
        private static string OutPath => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Pictorial", "RTCG_Showcase.mp4"));

        private MediaEncoder encoder;
        private RenderTexture screen, flipped;
        private Texture2D frame;
        private bool recording, done;
        private int frames;
        private string title, subtitle;
        private float captionTime, cardAlpha;
        private string cardTitle, cardSubtitle;
        private InputSettings.BackgroundBehavior oldBackground;
        private InputSettings.EditorInputBehaviorInPlayMode oldEditorInput;

        [MenuItem("Tools/RTCG/Record Showcase Video (MP4)")]
        private static void Record()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            EditorSceneManager.OpenScene(FirstScene);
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
                var go = new GameObject("Showcase recorder");
                DontDestroyOnLoad(go);
                go.AddComponent<ShowcaseRecorder>();
            };
        }

        private IEnumerator Start()
        {
            // Key presses are injected, so let them through even if the Game view is not focused.
            oldBackground = InputSystem.settings.backgroundBehavior;
            oldEditorInput = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;

            Time.captureFramerate = Fps;
            screen = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
            flipped = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32);
            frame = new Texture2D(W, H, TextureFormat.RGBA32, false);
            Directory.CreateDirectory(Path.GetDirectoryName(OutPath));
            var video = new VideoTrackEncoderAttributes(new H264EncoderAttributes
            {
                gopSize = 30,
                numConsecutiveBFrames = 2,
                profile = VideoEncodingProfile.H264High,
            })
            {
                frameRate = new MediaRational(Fps),
                width = W,
                height = H,
                includeAlpha = false,
                bitRateMode = VideoBitrateMode.High,
                targetBitRate = 6_000_000,
            };
            encoder = new MediaEncoder(OutPath, video);
            StartCoroutine(CaptureFrames());
            RTCGHud.Visible = false;

            // ---- The showcase ----
            // Captions use only commas and full stops as separators.
            yield return Card("Real Time Computer Graphics", "Showcase. Mini project 2026", 4);

            yield return Load(FirstScene, .5f);
            Caption("17 Sep. Product photo", "Glass monkey filled with liquid, made in Shader Graph, on an HDRP ocean");
            yield return Seconds(10);

            yield return Load("Assets/MonkeySubmission/MonkeyOutdoor_HDRP.unity", 2);
            string[] presets =
            {
                "Portrait, shallow depth of field",
                "Landscape, everything in focus",
                "Into the sun, bloom and lens flare",
                "Slow shutter while orbiting, motion blur",
                "Night, the lantern is the only light",
            };
            for (int i = 0; i < presets.Length; i++)
            {
                yield return Press(Key.Digit1 + i);
                Caption("24 Sep. Physical camera", presets[i]);
                yield return Seconds(i == 4 ? 6 : 5);
            }

            yield return Load("Assets/RTCG/Scenes/03_ShaderGraph_08Oct.unity", .5f);
            Caption("8 Oct. Shader Graph", "Liquid in glass, a hologram with Fresnel, scanlines and glitch, and the original scan");
            yield return Seconds(12);

            yield return Load("Assets/RTCG/Scenes/04_ComicShaders_15Oct.unity", .5f);
            yield return Press(Key.Digit1);
            Caption("15 Oct. Shader code in HLSL", "Comic monkey, halftone dots and an inverted hull outline");
            yield return Seconds(5);
            string[] comic = { "Halftone shading (Ronja Tutorials)", "Both combined", "Outline and cel shading (Adrian Miasik)" };
            for (int i = 0; i < comic.Length; i++)
            {
                yield return Press(Key.Digit2 + i);
                Caption("15 Oct. Shader code in HLSL", comic[i]);
                yield return Seconds(3.5f);
            }

            yield return Load("Assets/RTCG/Scenes/05b_Optimization_HDRP_29Oct.unity", 1);
            Caption("29 Oct. Optimisation", "900 monkeys, each with a LODGroup of 18338, 7827 and 933 triangles");
            yield return Seconds(6);
            var lab = FindAnyObjectByType<MonkeyOptimizationLab>();
            if (lab != null)
            {
                lab.colourByLod = true;
                typeof(MonkeyOptimizationLab).GetMethod("Apply", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(lab, null);
            }
            Caption("29 Oct. Optimisation", "Coloured by level of detail, far monkeys use the lighter meshes");
            yield return Seconds(6);

            yield return Load("Assets/RTCG/Scenes/06b_IBL_HDRI_05Nov.unity", 2);
            Caption("5 Nov. Image based lighting", "The HDRI is the sky, the diffuse light and the reflections, with a realtime reflection probe");
            yield return Seconds(14);

            Finish();
        }

        private IEnumerator Load(string path, float settle)
        {
            recording = false;
            title = null;
            EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            RTCGHud.Visible = false;
            yield return Seconds(settle);   // let exposure and probes settle before recording
            recording = true;
        }

        private static IEnumerator Press(Key key)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) yield break;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private static IEnumerator Seconds(float s) { yield return new WaitForSeconds(s); }

        // No on-screen camera specs (viewfinder bar, preset pop-ups) and no keyboard help in the video.
        private void LateUpdate()
        {
            ComicShowcase.HideHelp = true;
            foreach (var lab in FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (lab.GetType().Name != "MonkeyCameraLab") continue;
                const BindingFlags f = BindingFlags.Instance | BindingFlags.NonPublic;
                var hud = lab.GetType().GetField("hud", f);
                hud?.SetValue(lab, System.Enum.ToObject(hud.FieldType, 0));   // HudLevel.Clean
                lab.GetType().GetField("toast", f)?.SetValue(lab, null);
            }
        }

        private void Caption(string t, string s)
        {
            title = t;
            subtitle = s;
            captionTime = Time.time;
        }

        private IEnumerator Card(string t, string s, float duration)
        {
            cardTitle = t;
            cardSubtitle = s;
            recording = true;
            float start = Time.time;
            while (Time.time - start < duration)
            {
                float k = Time.time - start;
                cardAlpha = Mathf.Clamp01(Mathf.Min(k / .6f, (duration - k) / .6f) + .0001f);
                yield return null;
            }
            cardTitle = null;
        }

        private IEnumerator CaptureFrames()
        {
            var endOfFrame = new WaitForEndOfFrame();
            while (!done)
            {
                yield return endOfFrame;
                if (!recording || done) continue;
                if (screen.width != Screen.width || screen.height != Screen.height)
                {
                    screen.Release();
                    screen = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32);
                }
                ScreenCapture.CaptureScreenshotIntoRenderTexture(screen);
                // The capture is upside down on D3D/Vulkan/Metal; flip it while scaling to 1920x1080.
                if (SystemInfo.graphicsUVStartsAtTop) Graphics.Blit(screen, flipped, new Vector2(1, -1), new Vector2(0, 1));
                else Graphics.Blit(screen, flipped);
                var previous = RenderTexture.active;
                RenderTexture.active = flipped;
                frame.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                frame.Apply(false);
                RenderTexture.active = previous;
                encoder.AddFrame(frame);
                frames++;
            }
        }

        private void OnGUI()
        {
            float scale = Screen.height / 1080f;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1));
            float w = Screen.width / scale;

            if (cardTitle != null)
            {
                GUI.color = new Color(0, 0, 0, 1);
                GUI.DrawTexture(new Rect(0, 0, w, 1080), Texture2D.whiteTexture);
                GUI.color = new Color(1, 1, 1, cardAlpha);
                GUI.Label(new Rect(0, 440, w, 90), cardTitle, Style(64, FontStyle.Bold, TextAnchor.MiddleCenter));
                GUI.Label(new Rect(0, 540, w, 60), cardSubtitle, Style(30, FontStyle.Normal, TextAnchor.MiddleCenter, new Color(.8f, .8f, .82f)));
                GUI.color = Color.white;
                return;
            }
            if (title == null) return;

            float a = Mathf.Clamp01((Time.time - captionTime) / .4f);
            var titleStyle = Style(36, FontStyle.Bold, TextAnchor.UpperLeft);
            var subStyle = Style(26, FontStyle.Normal, TextAnchor.UpperLeft, new Color(.88f, .88f, .9f));
            float boxW = Mathf.Max(titleStyle.CalcSize(new GUIContent(title)).x, subStyle.CalcSize(new GUIContent(subtitle)).x) + 56;
            GUI.color = new Color(0, 0, 0, .62f * a);
            GUI.DrawTexture(new Rect(40, 1080 - 170, boxW, 116), Texture2D.whiteTexture);
            GUI.color = new Color(1, .82f, .35f, a);
            GUI.DrawTexture(new Rect(40, 1080 - 170, 6, 116), Texture2D.whiteTexture);
            GUI.color = new Color(1, 1, 1, a);
            GUI.Label(new Rect(68, 1080 - 158, boxW, 48), title, titleStyle);
            GUI.Label(new Rect(68, 1080 - 108, boxW, 40), subtitle, subStyle);
            GUI.color = Color.white;
        }

        private static GUIStyle Style(int size, FontStyle style, TextAnchor anchor, Color? colour = null)
        {
            var s = new GUIStyle(GUI.skin.label) { fontSize = size, fontStyle = style, alignment = anchor, wordWrap = false };
            s.normal.textColor = colour ?? Color.white;
            return s;
        }

        private void Finish()
        {
            done = true;
            recording = false;
            encoder.Dispose();
            Time.captureFramerate = 0;
            InputSystem.settings.backgroundBehavior = oldBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
            Debug.Log($"[Showcase] Wrote {frames} frames ({frames / (float)Fps:0.0} s) to {OutPath}, " +
                      $"{new FileInfo(OutPath).Length / 1e6f:0.0} MB");
            ComicShowcase.HideHelp = false;
            EditorApplication.ExitPlaymode();
        }

        private void OnDestroy()
        {
            if (done) return;
            done = true;
            encoder?.Dispose();   // stopped early: keep what was recorded
            Time.captureFramerate = 0;
            InputSystem.settings.backgroundBehavior = oldBackground;
            InputSystem.settings.editorInputBehaviorInPlayMode = oldEditorInput;
        }
    }
}
#endif
