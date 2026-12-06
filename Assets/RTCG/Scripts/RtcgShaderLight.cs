using UnityEngine;

/// <summary>
/// HDRP has no GetMainLight() for hand-written shaders, so this passes one directional light
/// (direction and colour) and a simple distance fog to the RTCG code shaders as global values.
/// </summary>
[ExecuteAlways, RequireComponent(typeof(Light))]
public sealed class RtcgShaderLight : MonoBehaviour
{
    public float brightness = 1;
    public bool fog;
    public Color fogColor = Color.gray;
    public float fogStart = 8, fogEnd = 30;

    private void Update()
    {
        var light = GetComponent<Light>();
        Color colour = light.color.linear * brightness;
        if (light.useColorTemperature) colour *= Mathf.CorrelatedColorTemperatureToRGB(light.colorTemperature);
        Shader.SetGlobalVector("_RTCG_LightDir", -transform.forward);
        Shader.SetGlobalColor("_RTCG_LightColor", light.isActiveAndEnabled ? colour : Color.black);
        Shader.SetGlobalColor("_RTCG_FogColor", fogColor.linear);
        Shader.SetGlobalVector("_RTCG_Fog", new Vector4(fogStart, fogEnd, fog ? 1 : 0, 0));
    }
}
