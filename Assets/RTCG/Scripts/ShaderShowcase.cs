using UnityEngine;
using UnityEngine.InputSystem;

namespace RTCG
{
    /// <summary>
    /// 15 OCT (code shaders) and 8 OCT (Shader Graph) — animates the dissolve amount on the
    /// showcased monkeys, spins them, and labels each one.
    /// </summary>
    public class ShaderShowcase : MonoBehaviour
    {
        public string title = "15 OCT · Shader programming";
        public Renderer[] animatedRenderers;          // any renderer whose material has _DissolveAmount
        public Transform[] spinners;
        public Transform[] labelAnchors;
        public string[] labels;
        public float spinSpeed = 15f;
        public float cycleSpeed = 0.5f;
        [TextArea] public string[] notes;

        Material[] m_Mats;
        float m_T;
        bool m_Paused, m_Spin = true;
        Camera m_Cam;

        void Start()
        {
            m_Cam = Camera.main;
            m_Mats = new Material[animatedRenderers.Length];
            for (int i = 0; i < animatedRenderers.Length; i++)
                if (animatedRenderers[i] != null) m_Mats[i] = animatedRenderers[i].material; // instance, keeps asset clean
        }

        void Update()
        {
            RTCGHud.PollToggle();
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.spaceKey.wasPressedThisFrame) m_Paused = !m_Paused;
                if (k.tKey.wasPressedThisFrame) m_Spin = !m_Spin;
            }
            if (!m_Paused) m_T += Time.deltaTime;
            float amount = 0.5f - 0.5f * Mathf.Cos(m_T * cycleSpeed * Mathf.PI); // 0 → 1 → 0
            foreach (var m in m_Mats)
                if (m != null && m.HasProperty("_DissolveAmount")) m.SetFloat("_DissolveAmount", amount * 0.92f);
            if (m_Spin)
                foreach (var s in spinners)
                    if (s != null) s.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
        }

        void OnGUI()
        {
            var lines = new System.Collections.Generic.List<string>();
            if (notes != null) lines.AddRange(notes);
            lines.Add("");
            lines.Add($"Space: pause dissolve {RTCGHud.OnOff(!m_Paused)}   T: spin {RTCGHud.OnOff(m_Spin)}   RMB drag: orbit");
            RTCGHud.Panel(title, lines.ToArray());
            if (labelAnchors == null) return;
            for (int i = 0; i < labelAnchors.Length && i < labels.Length; i++)
                if (labelAnchors[i] != null) RTCGHud.WorldLabel(m_Cam, labelAnchors[i].position, labels[i]);
        }
    }
}
