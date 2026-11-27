using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RTCG
{
    /// <summary>
    /// 5 NOV — Image-based lighting. The only light source in the scene is the HDRI sky:
    /// it is the background, the diffuse (ambient probe) lighting and the specular reflections.
    /// </summary>
    public class IBLDemo : MonoBehaviour
    {
        public Volume volume;
        public Cubemap[] hdris;
        public string[] hdriNames;
        public HDAdditionalCameraData cameraData;
        public Renderer[] monkeyRenderers;
        public Material[] monkeyMaterials;
        public string[] materialNames;
        public float rotateSpeed = 12f;

        HDRISky m_Sky;
        int m_Hdri, m_Mat;
        bool m_Rotate = true, m_ShowBackground = true;

        void Start()
        {
            volume.profile.TryGet(out m_Sky);
            ApplyHdri();
            ApplyMaterial();
        }

        void ApplyHdri()
        {
            if (m_Sky != null && hdris.Length > 0) m_Sky.hdriSky.value = hdris[m_Hdri];
        }

        void ApplyMaterial()
        {
            if (monkeyMaterials == null || monkeyMaterials.Length == 0) return;
            foreach (var r in monkeyRenderers)
                if (r != null) r.sharedMaterial = monkeyMaterials[m_Mat];
        }

        void Update()
        {
            RTCGHud.PollToggle();
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.hKey.wasPressedThisFrame && hdris.Length > 0) { m_Hdri = (m_Hdri + 1) % hdris.Length; ApplyHdri(); }
                if (k.mKey.wasPressedThisFrame && monkeyMaterials.Length > 0) { m_Mat = (m_Mat + 1) % monkeyMaterials.Length; ApplyMaterial(); }
                if (k.rKey.wasPressedThisFrame) m_Rotate = !m_Rotate;
                if (k.bKey.wasPressedThisFrame)
                {
                    m_ShowBackground = !m_ShowBackground;
                    if (cameraData != null)
                    {
                        cameraData.clearColorMode = m_ShowBackground ? HDAdditionalCameraData.ClearColorMode.Sky : HDAdditionalCameraData.ClearColorMode.Color;
                        cameraData.backgroundColorHDR = new Color(0.02f, 0.02f, 0.025f);
                    }
                }
            }
            if (m_Rotate && m_Sky != null)
                m_Sky.rotation.value = Mathf.Repeat(m_Sky.rotation.value + rotateSpeed * Time.deltaTime, 360f);
        }

        void OnGUI()
        {
            string hdri = hdriNames != null && m_Hdri < hdriNames.Length ? hdriNames[m_Hdri] : "HDRI";
            string mat = materialNames != null && m_Mat < materialNames.Length ? materialNames[m_Mat] : "";
            RTCGHud.Panel("5 NOV · Image-based lighting",
                "No lights in this scene: everything is lit by the HDRI.",
                "  • background  • diffuse ambient (SH probe)  • specular reflections",
                "",
                $"H: environment = <color=#FFD25A>{hdri}</color>",
                $"M: monkey material = <color=#FFD25A>{mat}</color>",
                $"R: rotate environment {RTCGHud.OnOff(m_Rotate)}   ({(m_Sky != null ? m_Sky.rotation.value : 0f):0}°)",
                $"B: show HDRI as background {RTCGHud.OnOff(m_ShowBackground)}  (lighting stays when hidden)",
                "RMB drag: orbit   Scroll: zoom");
        }
    }
}
