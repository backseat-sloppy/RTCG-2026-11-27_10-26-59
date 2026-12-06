using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

/// <summary>
/// An image-based light meter, like the metering sensor in a real camera.
/// A small "sensor" camera renders the same view into a tiny HDR target with HDRP's exposure and
/// post-processing switched off, so it sees the real scene luminance in cd/m² (HDRP lights in
/// physical units). The pixels are read back asynchronously and reduced to a trimmed weighted log-average
/// luminance, a luminance histogram and an average colour (used for gray-world auto white balance).
/// HDRP's own auto exposure keeps its measurement on the GPU; this meter gives
/// <see cref="MonkeyCameraLab"/> a number it can turn into aperture, shutter and ISO.
/// </summary>
public sealed class CameraLightMeter : MonoBehaviour
{
    public enum Pattern { Average, CenterWeighted, Spot }

    public const int Width = 96, Height = 54;
    public const int Bins = 96;
    public const float HistogramMin = -12, HistogramMax = 18; // log2 scene luminance (cd/m²): night … sunlit

    public Pattern pattern = Pattern.CenterWeighted;
    /// <summary>Like HDRP's histogram exposure: ignore the darkest and brightest parts of the frame.</summary>
    [Range(0, .9f)] public float ignoreDark = .1f;
    [Range(.5f, 1)] public float ignoreBrightAbove = .95f;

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
    private readonly float[] logs = new float[Width * Height];
    private readonly float[] weights = new float[Width * Height];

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
        sensor.cullingMask = camera.cullingMask;
        // Meter the raw HDR scene, not the exposed and graded image.
        if (!go.TryGetComponent(out HDAdditionalCameraData data)) data = go.AddComponent<HDAdditionalCameraData>();
        data.antialiasing = HDAdditionalCameraData.AntialiasingMode.None;
        data.customRenderingSettings = true;
        foreach (var field in new[] { FrameSettingsField.ExposureControl, FrameSettingsField.Postprocess })
        {
            data.renderingPathCustomFrameSettingsOverrideMask.mask[(uint)field] = true;
            data.renderingPathCustomFrameSettings.SetEnabled(field, false);
        }
    }

    private void LateUpdate()
    {
        if (sensor == null) return;
        sensor.fieldOfView = source.fieldOfView;
        sensor.nearClipPlane = source.nearClipPlane;
        sensor.farClipPlane = source.farClipPlane;
        if (!pending)
        {
            pending = true;
            AsyncGPUReadback.Request(target, 0, TextureFormat.RGBAFloat, OnReadback);
        }
    }

    /// <summary>Weighted mean of log luminance between two percentiles, so a black sky or the sun disk cannot drag the reading.</summary>
    private float TrimmedMean(int count, double weightSum)
    {
        Array.Sort(logs, weights, 0, count);
        double low = weightSum * ignoreDark, high = weightSum * ignoreBrightAbove, seen = 0, sum = 0, used = 0;
        for (int i = 0; i < count; i++)
        {
            double from = Math.Max(seen, low), to = Math.Min(seen + weights[i], high);
            if (to > from) { sum += (to - from) * logs[i]; used += to - from; }
            seen += weights[i];
        }
        return used > 0 ? (float)(sum / used) : logs[count / 2];
    }

    private void OnReadback(AsyncGPUReadbackRequest request)
    {
        pending = false;
        if (this == null || request.hasError) return;
        var pixels = request.GetData<Color>();
        Array.Clear(histogram, 0, Bins);

        double weightSum = 0, r = 0, g = 0, b = 0;
        int count = 0;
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
            float log = Mathf.Log(Mathf.Clamp(luminance, 1e-4f, 65000f), 2);
            int bin = Mathf.Clamp((int)((log - HistogramMin) / (HistogramMax - HistogramMin) * Bins), 0, Bins - 1);
            histogram[bin] += 1;

            if (weight <= 0) continue;
            logs[count] = log;
            weights[count++] = weight;
            weightSum += weight;
            // Colour average for white balance, normalised per pixel so bright pixels don't dominate.
            float n = 1 / Mathf.Max(luminance, 1e-4f);
            r += weight * Mathf.Min(c.r * n, 4);
            g += weight * Mathf.Min(c.g * n, 4);
            b += weight * Mathf.Min(c.b * n, 4);
        }
        if (weightSum <= 0) return;

        LogAverage = TrimmedMean(count, weightSum);
        AverageColor = new Color((float)(r / weightSum), (float)(g / weightSum), (float)(b / weightSum));
        float peak = 0;
        foreach (var bin in histogram) peak = Mathf.Max(peak, bin);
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
