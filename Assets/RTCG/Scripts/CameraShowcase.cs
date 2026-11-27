using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace RTCG
{
    /// <summary>
    /// 24 SEP — Camera parameters and post-processing in the gallery scene.
    /// Drives the scene Volume at runtime (a runtime copy of the profile, so the asset is untouched).
    /// </summary>
    public class CameraShowcase : MonoBehaviour
    {
        public Volume volume;
        public Light sunLight;
        public Renderer sunWindow;            // emissive window that dims with the sun
        public Transform[] focusTargets;
        public OrbitCamera orbit;
        public float focusSpeed = 2.5f;

        DepthOfField m_Dof;
        Bloom m_Bloom;
        ScreenSpaceLensFlare m_Flare;
        Exposure m_Exposure;
        Vignette m_Vignette;

        int m_FocusIndex;
        float m_FocusDistance;
        bool m_AutoOrbit;
        Material m_WindowMat;
        Color m_WindowEmission;
        Camera m_Cam;

        void Start()
        {
            m_Cam = GetComponent<Camera>();
            var p = volume.profile; // runtime instance
            p.TryGet(out m_Dof);
            p.TryGet(out m_Bloom);
            p.TryGet(out m_Flare);
            p.TryGet(out m_Exposure);
            p.TryGet(out m_Vignette);
            if (sunWindow != null)
            {
                m_WindowMat = sunWindow.material;
                m_WindowEmission = m_WindowMat.GetColor("_EmissiveColor");
            }
            m_FocusDistance = CurrentTargetDistance();
            if (orbit != null && focusTargets.Length > 0) { orbit.target = focusTargets[0].position; orbit.SnapToTarget(); }
        }

        float CurrentTargetDistance()
        {
            if (focusTargets == null || focusTargets.Length == 0) return 5f;
            return Vector3.Distance(transform.position, focusTargets[m_FocusIndex].position);
        }

        void Update()
        {
            RTCGHud.PollToggle();
            var k = Keyboard.current;
            if (k != null)
            {
                if (k.fKey.wasPressedThisFrame && focusTargets.Length > 0)
                {
                    m_FocusIndex = (m_FocusIndex + 1) % focusTargets.Length;
                    if (orbit != null) orbit.target = focusTargets[m_FocusIndex].position;
                }
                if (k.dKey.wasPressedThisFrame && m_Dof != null) m_Dof.active = !m_Dof.active;
                if (k.bKey.wasPressedThisFrame && m_Bloom != null) m_Bloom.active = !m_Bloom.active;
                if (k.gKey.wasPressedThisFrame && m_Flare != null) m_Flare.active = !m_Flare.active;
                if (k.vKey.wasPressedThisFrame && m_Vignette != null) m_Vignette.active = !m_Vignette.active;
                if (k.lKey.wasPressedThisFrame && sunLight != null)
                {
                    sunLight.enabled = !sunLight.enabled;
                    if (m_WindowMat != null)
                        m_WindowMat.SetColor("_EmissiveColor", sunLight.enabled ? m_WindowEmission : m_WindowEmission * 0.02f);
                }
                if (k.xKey.wasPressedThisFrame && m_Exposure != null)
                    m_Exposure.mode.value = m_Exposure.mode.value == ExposureMode.Fixed ? ExposureMode.Automatic : ExposureMode.Fixed;
                if (k.aKey.wasPressedThisFrame && m_Exposure != null)
                    m_Exposure.adaptationMode.value = m_Exposure.adaptationMode.value == AdaptationMode.Progressive ? AdaptationMode.Fixed : AdaptationMode.Progressive;
                float step = 0f;
                if (k.equalsKey.wasPressedThisFrame || k.numpadPlusKey.wasPressedThisFrame) step = 0.5f;
                if (k.minusKey.wasPressedThisFrame || k.numpadMinusKey.wasPressedThisFrame) step = -0.5f;
                if (step != 0f && m_Exposure != null)
                {
                    if (m_Exposure.mode.value == ExposureMode.Fixed) m_Exposure.fixedExposure.value -= step; // higher EV = darker
                    else m_Exposure.compensation.value += step;
                }
                if (k.spaceKey.wasPressedThisFrame) m_AutoOrbit = !m_AutoOrbit;
            }
            if (orbit != null) orbit.autoRotateSpeed = m_AutoOrbit ? 12f : 0f;

            // Smoothly pull focus to the selected statue (manual DoF ranges, in metres from the camera).
            float target = CurrentTargetDistance();
            m_FocusDistance = Mathf.Lerp(m_FocusDistance, target, 1f - Mathf.Exp(-focusSpeed * Time.deltaTime));
            if (m_Dof != null)
            {
                float d = m_FocusDistance;
                m_Dof.nearFocusStart.value = Mathf.Max(0f, d * 0.25f);
                m_Dof.nearFocusEnd.value = Mathf.Max(0.05f, d * 0.8f);
                m_Dof.farFocusStart.value = d * 1.15f;
                m_Dof.farFocusEnd.value = d * 2.2f;
            }
        }

        void OnGUI()
        {
            string expMode = m_Exposure != null ? m_Exposure.mode.value.ToString() : "-";
            string expValue = m_Exposure == null ? "-" :
                (m_Exposure.mode.value == ExposureMode.Fixed ? $"fixed EV {m_Exposure.fixedExposure.value:0.0}" : $"compensation {m_Exposure.compensation.value:+0.0;-0.0;0}");
            string adapt = m_Exposure != null ? m_Exposure.adaptationMode.value.ToString() : "-";
            RTCGHud.Panel("24 SEP · Camera parameters & post-processing",
                $"F: focus next statue  (#{m_FocusIndex + 1}, {m_FocusDistance:0.00} m)",
                $"D: depth of field {RTCGHud.OnOff(m_Dof != null && m_Dof.active)}",
                $"L: sun light {RTCGHud.OnOff(sunLight != null && sunLight.enabled)}   ← watch auto-exposure adapt",
                $"X: exposure mode = {expMode}   A: adaptation = {adapt}",
                $"+/-: {expValue}",
                $"B: bloom {RTCGHud.OnOff(m_Bloom != null && m_Bloom.active)}   G: lens flare {RTCGHud.OnOff(m_Flare != null && m_Flare.active)}   V: vignette {RTCGHud.OnOff(m_Vignette != null && m_Vignette.active)}",
                $"Space: auto orbit {RTCGHud.OnOff(m_AutoOrbit)}   RMB drag: orbit   Scroll: zoom");
            if (focusTargets != null)
                for (int i = 0; i < focusTargets.Length; i++)
                    if (i == m_FocusIndex) RTCGHud.WorldLabel(m_Cam, focusTargets[i].position + Vector3.up * 0.55f, "● in focus");
        }
    }
}
