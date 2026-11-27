using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public sealed class MonkeyCameraLab : MonoBehaviour
{
    public Volume volume;
    public Light sunlight;
    public float subjectFocus;
    public float backgroundFocus;

    private DepthOfField focus;
    private Bloom bloom;
    private ColorAdjustments color;
    private bool farFocus;
    private bool adaptation = true;
    private bool showControls = true;
    private float exposureBias;
    private Rect showButton = new Rect(16, 16, 128, 26);

    private void Awake()
    {
        var profile = volume.profile;
        profile.TryGet(out focus);
        profile.TryGet(out bloom);
        profile.TryGet(out color);
    }

    private void Update()
    {
        var keyboard = Keyboard.current;
        if (keyboard == null)
            return;

        if (keyboard.lKey.wasPressedThisFrame) sunlight.enabled = !sunlight.enabled;
        if (keyboard.eKey.wasPressedThisFrame) adaptation = !adaptation;
        if (keyboard.fKey.wasPressedThisFrame) farFocus = !farFocus;
        if (keyboard.dKey.wasPressedThisFrame) focus.active = !focus.active;
        if (keyboard.bKey.wasPressedThisFrame) bloom.active = !bloom.active;
        if (keyboard.hKey.wasPressedThisFrame) showControls = !showControls;
        if (keyboard.minusKey.wasPressedThisFrame) exposureBias = Mathf.Max(-3, exposureBias - .25f);
        if (keyboard.equalsKey.wasPressedThisFrame) exposureBias = Mathf.Min(3, exposureBias + .25f);
        if (keyboard.rKey.wasPressedThisFrame) ResetDemo();

        // URP has fixed exposure. This scripted exercise uses the known light state
        // to demonstrate the timing of adaptation without claiming to meter the image.
        float exposureTarget = exposureBias + (adaptation && !sunlight.enabled ? 1.1f : 0);
        color.postExposure.value = Mathf.Lerp(color.postExposure.value, exposureTarget,
            1 - Mathf.Exp(-1.8f * Time.unscaledDeltaTime));
        focus.focusDistance.value = Mathf.Lerp(focus.focusDistance.value,
            farFocus ? backgroundFocus : subjectFocus, 1 - Mathf.Exp(-4 * Time.unscaledDeltaTime));
    }

    private void ResetDemo()
    {
        sunlight.enabled = focus.active = bloom.active = adaptation = true;
        farFocus = false;
        exposureBias = 0;
    }

    private void OnGUI()
    {
        if (color == null) return;
        var previousMatrix = GUI.matrix;
        float scale = Mathf.Max(1, Screen.height / 650f);
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1)) * previousMatrix;
        if (!showControls)
        {
            if (GUI.Button(showButton, "Controls (H)")) showControls = true;
            GUI.matrix = previousMatrix;
            return;
        }
        GUILayout.BeginArea(new Rect(16, 16, 330, 142), GUI.skin.box);
        GUILayout.Label("Monkey Outdoor Camera Lab");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button($"Sun {(sunlight.enabled ? "on" : "off")} (L)")) sunlight.enabled = !sunlight.enabled;
        if (GUILayout.Button($"Scripted exposure {(adaptation ? "on" : "off")} (E)")) adaptation = !adaptation;
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button($"Focus: {(farFocus ? "rocks" : "monkey")} (F)")) farFocus = !farFocus;
        if (GUILayout.Button($"DoF {(focus.active ? "on" : "off")} (D)")) focus.active = !focus.active;
        if (GUILayout.Button($"Bloom {(bloom.active ? "on" : "off")} (B)")) bloom.active = !bloom.active;
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("−")) exposureBias = Mathf.Max(-3, exposureBias - .25f);
        GUILayout.Label($"{color.postExposure.value:+0.00;-0.00;0.00} EV");
        if (GUILayout.Button("+")) exposureBias = Mathf.Min(3, exposureBias + .25f);
        if (GUILayout.Button("Reset (R)")) ResetDemo();
        if (GUILayout.Button("Hide (H)")) showControls = false;
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
        GUI.matrix = previousMatrix;
    }
}
