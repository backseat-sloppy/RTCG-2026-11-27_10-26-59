using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Puts the project back on HDRP: the default pipeline and every quality level get the HDRP asset
/// they had when the project was created (High Fidelity / Balanced / Performant).
/// </summary>
internal static class RenderPipelineSwitch
{
    private static readonly string[] QualityAssets =
    {
        "Assets/Settings/HDRP High Fidelity.asset",
        "Assets/Settings/HDRP Balanced.asset",
        "Assets/Settings/HDRP Performant.asset",
    };

    [MenuItem("Tools/RTCG/Render Pipeline/HDRP")]
    private static void UseHdrp()
    {
        var main = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(QualityAssets[0]);
        if (main == null) { Debug.LogError("HDRP High Fidelity asset not found."); return; }
        GraphicsSettings.defaultRenderPipeline = main;

        int current = QualitySettings.GetQualityLevel();
        for (int i = 0; i < QualitySettings.names.Length; i++)
        {
            QualitySettings.SetQualityLevel(i, false);
            var asset = AssetDatabase.LoadAssetAtPath<RenderPipelineAsset>(QualityAssets[Mathf.Min(i, QualityAssets.Length - 1)]);
            QualitySettings.renderPipeline = asset;
        }
        QualitySettings.SetQualityLevel(0, true);   // High Fidelity, as in the original project
        AssetDatabase.SaveAssets();
        Debug.Log($"Render pipeline: {GraphicsSettings.currentRenderPipeline?.name} (quality level was {current}, now 0)");
    }
}
