using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// An image-based light meter, like the metering sensor in a real camera.
/// A small "sensor" camera renders the same view without post-processing into a tiny HDR
/// target, so it sees scene-linear luminance before any exposure or tone mapping is applied.
/// The pixels are read back asynchronously and reduced to a weighted log-average luminance,
/// a luminance histogram and an average colour (used for gray-world auto white balance).
/// URP has no built-in auto exposure; this is what drives it in <see cref="MonkeyCameraLab"/>.
/// </summary>
public sealed class CameraLightMeter : MonoBehaviour
{
    public enum Pattern { Average, CenterWeighted, Spot }

    public const int Width = 96, Height = 54;
    public const int Bins = 96;
    public const float HistogramMin = -16, HistogramMax = 8; // log2 scene luminance

    public Pattern pattern = Pattern.CenterWeighted;

    /// <summary>Weighted mean of log2(luminance) of the scene, before exposure.</summary>
    public float LogAverage { get; private set; }
    /// <summary>Weighted mean linear colour (clamped), for gray-world white balance.</summary>
    public Color AverageColor { get; private set; } = Color.gray;
    /// <summary>Normalised (peak = 1) histogram of log2 luminance, unweighted.</summary>
    public readonly float[] histogram = new float[Bins];
    public int Readings { get; private set; }

    private Camera source;
    private Camera sensor;
    private RenderTexture target;
    private bool pending;

    public void Init(Camera camera)
    {
        source = camera;
        target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGBHalf) { name = "Light meter sensor" };
        target.Create();

        var go = new GameObject("Light meter sensor") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(camera.transform, false);
        sensor = go.AddComponent<Camera>();
        sensor.targetTexture = target;
        sensor.depth = camera.depth - 1;
        sensor.allowHDR = true;
        sensor.allowMSAA = false;
        sensor.clearFlags = camera.clearFlags;
        sensor.backgroundColor = camera.backgroundColor;
        sensor.cullingMask = camera.cullingMask;
        var data = sensor.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = false;   // meter the raw HDR scene, not the graded image
        data.antialiasing = AntialiasingMode.None;
        data.requiresColorTexture = false;
        data.requiresDepthTexture = false;
    }

    private void LateUpdate()
    {
        if (sensor == null) return;
        sensor.fieldOfView = source.fieldOfView;
        sensor.clearFlags = source.clearFlags;
        sensor.backgroundColor = source.backgroundColor;
        sensor.nearClipPlane = source.nearClipPlane;
        sensor.farClipPlane = source.farClipPlane;
        if (!pending)
        {
            pending = true;
            AsyncGPUReadback.Request(target, 0, TextureFormat.RGBAFloat, OnReadback);
        }
    }

    private void OnReadback(AsyncGPUReadbackRequest request)
    {
        pending = false;
        if (this == null || request.hasError) return;
        var pixels = request.GetData<Color>();
        Array.Clear(histogram, 0, Bins);

        double weightSum = 0, logSum = 0, r = 0, g = 0, b = 0;
        float aspect = (float)Width / Height;
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            var c = pixels[y * Width + x];
            float luminance = .2126f * c.r + .7152f * c.g + .0722f * c.b;
            if (!(luminance >= 0) || float.IsInfinity(luminance)) continue;

            float u = ((x + .5f) / Width - .5f) * aspect;
            float v = (y + .5f) / Height - .5f;
            float d2 = u * u + v * v;
            float weight = pattern switch
            {
                Pattern.Average => 1f,
                Pattern.CenterWeighted => Mathf.Exp(-d2 / (2 * .22f * .22f)),
                _ => d2 < .07f * .07f ? 1f : 0f,
            };

            // Clamp so the sun disk cannot swamp the reading (like the clipped top of a histogram).
            float log = Mathf.Log(Mathf.Clamp(luminance, 1e-6f, 64f), 2);
            int bin = Mathf.Clamp((int)((log - HistogramMin) / (HistogramMax - HistogramMin) * Bins), 0, Bins - 1);
            histogram[bin] += 1;

            logSum += weight * log;
            weightSum += weight;
            r += weight * Mathf.Min(c.r, 8);
            g += weight * Mathf.Min(c.g, 8);
            b += weight * Mathf.Min(c.b, 8);
        }
        if (weightSum <= 0) return;

        LogAverage = (float)(logSum / weightSum);
        AverageColor = new Color((float)(r / weightSum), (float)(g / weightSum), (float)(b / weightSum));
        float peak = 0;
        foreach (var count in histogram) peak = Mathf.Max(peak, count);
        if (peak > 0)
            for (int i = 0; i < Bins; i++) histogram[i] /= peak;
        Readings++;
    }

    private void OnDestroy()
    {
        if (sensor != null) Destroy(sensor.gameObject);
        if (target != null) target.Release();
    }
}
