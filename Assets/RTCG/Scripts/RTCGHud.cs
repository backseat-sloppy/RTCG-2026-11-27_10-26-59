using UnityEngine;
using UnityEngine.InputSystem;

namespace RTCG
{
    /// <summary>Small IMGUI helpers shared by all the exercise scenes. F1 hides the HUD (for clean screenshots).</summary>
    public static class RTCGHud
    {
        public static bool Visible = true;
        static GUIStyle s_Box, s_Label;
        static int s_LastToggleFrame = -1;

        static void Init()
        {
            if (s_Box != null) return;
            s_Box = new GUIStyle(GUI.skin.box)
            {
                alignment = TextAnchor.UpperLeft,
                fontSize = 14,
                richText = true,
                wordWrap = false,
                padding = new RectOffset(12, 12, 10, 10)
            };
            s_Box.normal.textColor = Color.white;
            s_Label = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 15,
                richText = true,
                fontStyle = FontStyle.Bold
            };
            s_Label.normal.textColor = Color.white;
        }

        /// <summary>Call from Update in any controller; handles the F1 toggle once per frame.</summary>
        public static void PollToggle()
        {
            if (s_LastToggleFrame == Time.frameCount) return;
            s_LastToggleFrame = Time.frameCount;
            var k = Keyboard.current;
            if (k != null && k.f1Key.wasPressedThisFrame) Visible = !Visible;
        }

        public static void Panel(string title, params string[] lines)
        {
            if (!Visible) return;
            Init();
            string text = "<b><size=16>" + title + "</size></b>\n" + string.Join("\n", lines) + "\n<color=#9a9a9a>F1: hide HUD</color>";
            var content = new GUIContent(text);
            float w = 0f;
            foreach (var line in text.Split('\n'))
                w = Mathf.Max(w, s_Box.CalcSize(new GUIContent(line)).x);
            w = Mathf.Clamp(w + 8f, 260f, Screen.width * 0.6f);
            float h = s_Box.CalcHeight(content, w);
            GUI.color = new Color(1, 1, 1, 0.92f);
            GUI.Box(new Rect(12, 12, w, h), content, s_Box);
            GUI.color = Color.white;
        }

        public static void WorldLabel(Camera cam, Vector3 worldPos, string text)
        {
            if (!Visible || cam == null) return;
            Init();
            Vector3 sp = cam.WorldToScreenPoint(worldPos);
            if (sp.z <= 0) return;
            var r = new Rect(sp.x - 150, Screen.height - sp.y - 14, 300, 28);
            var shadow = new Rect(r.x + 1, r.y + 1, r.width, r.height);
            var c = s_Label.normal.textColor;
            s_Label.normal.textColor = Color.black;
            GUI.Label(shadow, text, s_Label);
            s_Label.normal.textColor = c;
            GUI.Label(r, text, s_Label);
        }

        public static string OnOff(bool b) => b ? "<color=#7CFC7C>ON</color>" : "<color=#FF7C7C>OFF</color>";
    }

    /// <summary>Smoothed frames-per-second counter.</summary>
    public class FpsCounter
    {
        float m_Avg;
        public float Fps => m_Avg > 0 ? 1f / m_Avg : 0f;
        public float Ms => m_Avg * 1000f;
        public void Tick()
        {
            float dt = Time.unscaledDeltaTime;
            m_Avg = m_Avg <= 0 ? dt : Mathf.Lerp(m_Avg, dt, 0.05f);
        }
    }
}
