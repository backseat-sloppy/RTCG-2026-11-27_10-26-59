using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// Scene setup for the hand-written shaders in HDRP (15 Oct comic, 12 Nov mesh analysis):
/// a solid background colour, and a volume that keeps the colours exactly as the shader outputs them
/// (exposure multiplier 1, no tonemapping, no bloom, no fog).
/// </summary>
internal static class HdrpFlatScene
{
    public static void Camera(Camera camera, Color background)
    {
        if (!camera.TryGetComponent(out HDAdditionalCameraData data))
            data = camera.gameObject.AddComponent<HDAdditionalCameraData>();
        data.clearColorMode = HDAdditionalCameraData.ClearColorMode.Color;
        data.backgroundColorHDR = background.linear;
        data.antialiasing = HDAdditionalCameraData.AntialiasingMode.SubpixelMorphologicalAntiAliasing;
    }

    public static void Volume(string profilePath)
    {
        AssetDatabase.DeleteAsset(profilePath);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, profilePath);
        var exposure = profile.Add<Exposure>();
        exposure.mode.Override(ExposureMode.Fixed);
        exposure.fixedExposure.Override(-Mathf.Log(1.2f, 2));   // HDRP divides by 1.2·2^EV: this makes it 1
        profile.Add<Tonemapping>().mode.Override(TonemappingMode.None);
        profile.Add<Bloom>().intensity.Override(0);
        profile.Add<MotionBlur>().intensity.Override(0);
        profile.Add<Vignette>().intensity.Override(0);
        profile.Add<Fog>().enabled.Override(false);
        foreach (var component in profile.components) AssetDatabase.AddObjectToAsset(component, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var volume = new GameObject("Flat colour volume (HDRP)").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 10;
        volume.sharedProfile = profile;
    }
}
